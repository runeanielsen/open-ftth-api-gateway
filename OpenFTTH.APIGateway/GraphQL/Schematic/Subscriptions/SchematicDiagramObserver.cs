using DAX.EventProcessing.Dispatcher;
using OpenFTTH.Results;
using Microsoft.Extensions.Logging;
using OpenFTTH.CQRS;
using OpenFTTH.Events.UtilityNetwork;
using OpenFTTH.Schematic.API.Model.DiagramLayout;
using OpenFTTH.Schematic.API.Queries;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;

namespace OpenFTTH.APIGateway.GraphQL.Schematic.Subscriptions
{
    public class SchematicDiagramObserver : IObserver<RouteNetworkElementContainedEquipmentUpdated>
    {
        private readonly ILogger<SchematicDiagramObserver> _logger;
        private readonly ITypedEventObservable<RouteNetworkElementContainedEquipmentUpdated> _typedEventObservable;
        private readonly IQueryDispatcher _queryDispatcher;
        private readonly ConcurrentDictionary<Guid, Subject<Diagram>> _observableByRouteNetworkElementId = new();
        // Guards adding and removing subjects, so a new subscriber never ends up on a subject that is being removed.
        private readonly object _subscriptionLock = new();

        public SchematicDiagramObserver(
            ILogger<SchematicDiagramObserver> logger,
            ITypedEventObservable<RouteNetworkElementContainedEquipmentUpdated> typedEventObservable,
            IQueryDispatcher queryDispatcher)
        {
            _logger = logger;
            _typedEventObservable = typedEventObservable;
            _queryDispatcher = queryDispatcher;
            _typedEventObservable.OnEvent.Subscribe(this);
        }

        public IObservable<Diagram> WhenDiagramNeedsUpdate(Guid routeNetworkElementId)
        {
            return Observable.Create<Diagram>(observer =>
            {
                IDisposable subscription;
                lock (_subscriptionLock)
                {
                    var subject = _observableByRouteNetworkElementId.GetOrAdd(routeNetworkElementId, _ => new Subject<Diagram>());
                    subscription = subject.Subscribe(observer);
                }

                return Disposable.Create(() => Unsubscribe(routeNetworkElementId, subscription));
            });
        }

        private void Unsubscribe(Guid routeNetworkElementId, IDisposable subscription)
        {
            lock (_subscriptionLock)
            {
                subscription.Dispose();

                // Remove the subject when the last subscriber is gone, so we stop building diagrams nobody listens to.
                // The subject is not disposed, since a diagram build in progress might still call OnNext on it.
                if (_observableByRouteNetworkElementId.TryGetValue(routeNetworkElementId, out var subject) && !subject.HasObservers)
                {
                    _observableByRouteNetworkElementId.TryRemove(routeNetworkElementId, out _);
                }
            }
        }

        public void Ping(Guid routeNetworkElementId)
        {
            if (HasSubscribers(routeNetworkElementId))
            {
                PublishDiagram(routeNetworkElementId);
            }
        }

        private bool HasSubscribers(Guid routeNetworkElementId)
        {
            return _observableByRouteNetworkElementId.TryGetValue(routeNetworkElementId, out var observable) && observable.HasObservers;
        }

        private void PublishDiagram(Guid routeNetworkElementId)
        {
            var diagram = GetDiagram(routeNetworkElementId);

            // The subject is looked up after the diagram is built, because it might have been replaced while building,
            // if the last subscriber left and a new one subscribed in the meantime.
            if (_observableByRouteNetworkElementId.TryGetValue(routeNetworkElementId, out var observable))
            {
                observable.OnNext(diagram);
            }
        }

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
            _logger.LogError(error, "Error received from the equipment updated event stream.");
        }

        void IObserver<RouteNetworkElementContainedEquipmentUpdated>.OnNext(RouteNetworkElementContainedEquipmentUpdated @event)
        {
            foreach (var routeNetworkElementId in @event.AffectedRouteNetworkElementIds)
            {
                if (HasSubscribers(routeNetworkElementId))
                {
                    // Don't update schematic diagram in case of fiber connectivity changes
                    if (@event.Category != null && @event.Category.StartsWith("FiberConnectivity"))
                        continue;

                    // Don't update schematic diagram in case of equipment structure changes (adding or removal of terminal structures)
                    if (@event.Category != null && @event.Category.StartsWith("EquipmentStructureModification"))
                        continue;

                    PublishDiagram(routeNetworkElementId);
                }
            }
        }

        private Diagram GetDiagram(Guid routeNetworkElementId)
        {
            // We catch all execeptions to avoid Topos retrying (calling the message handler again and again)
            // It does not matter that the failed event is never processed again, because it's just a notification topic
            try
            {
                var getDiagramQueryResult = _queryDispatcher.HandleAsync<GetDiagram, Result<GetDiagramResult>>(new GetDiagram(routeNetworkElementId)).Result;

                if (getDiagramQueryResult.IsFailed)
                {
                    _logger.LogError("Schematic diagram creation for route node element with id: {RouteNetworkElementId} failed with message: {ErrorMessage}", routeNetworkElementId, getDiagramQueryResult.Errors.First().Message);
                    return new Diagram();
                }

                return getDiagramQueryResult.Value.Diagram;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Schematic diagram creation for route node element with id: {RouteNetworkElementId} failed with message: {ExceptionMessage}", routeNetworkElementId, ex.Message);
                return new Diagram();
            }
        }
    }
}

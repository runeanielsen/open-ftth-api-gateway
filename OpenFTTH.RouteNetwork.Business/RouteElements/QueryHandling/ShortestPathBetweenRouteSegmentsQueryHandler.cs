using DAX.ObjectVersioning.Graph;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Newtonsoft.Json.Linq;
using OpenFTTH.CQRS;
using OpenFTTH.EventSourcing;
using OpenFTTH.Events.RouteNetwork.Infos;
using OpenFTTH.Results;
using OpenFTTH.RouteNetwork.API.Model;
using OpenFTTH.RouteNetwork.API.Queries;
using OpenFTTH.RouteNetwork.Business.RouteElements.Model;
using OpenFTTH.RouteNetwork.Business.RouteElements.StateHandling;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace OpenFTTH.RouteNetwork.Business.RouteElements.QueryHandlers
{
    public class ShortestPathBetweenRouteSegmentsQueryHandler : IQueryHandler<ShortestPathBetweenRouteSegments, Result<ShortestPathBetweenRouteSegmentsResult>>
    {
        private readonly ILogger<ShortestPathBetweenRouteSegmentsQueryHandler> _logger;
        private readonly IEventStore _eventStore;
        private readonly IRouteNetworkRepository _routeNetworkRepository;
        private readonly IRouteNetworkState _routeNetworkState;

        public ShortestPathBetweenRouteSegmentsQueryHandler(ILoggerFactory loggerFactory, IEventStore eventStore, IRouteNetworkRepository routeNetworkRepository, IRouteNetworkState routeNetworkState)
        {
            if (null == loggerFactory)
            {
                throw new ArgumentNullException("loggerFactory is null");
            }

            _logger = loggerFactory.CreateLogger<ShortestPathBetweenRouteSegmentsQueryHandler>();

            _eventStore = eventStore;
            _routeNetworkRepository = routeNetworkRepository;
            _routeNetworkState = routeNetworkState;
        }

        public Task<Result<ShortestPathBetweenRouteSegmentsResult>> HandleAsync(ShortestPathBetweenRouteSegments query)
        {
            var latestVersion = _routeNetworkState.GetLatestCommitedVersion();

            var sourceSegment = _routeNetworkState.GetRouteNetworkElement(query.SourceRouteSegmentId) as RouteSegment;
            if (sourceSegment == null)
            {
                return Task.FromResult(
                     Result.Fail<ShortestPathBetweenRouteSegmentsResult>(new FindNearestRouteSegmentsError(FindNearestRouteSegmentsErrorCodes.INVALID_QUERY_ARGUMENT_ERROR_LOOKING_UP_SPECIFIED_ROUTE_NETWORK_ELEMENT_BY_ID, $"Error looking up route network segment with id: {query.SourceRouteSegmentId}"))
                 );
            }

            if (sourceSegment.InV(latestVersion) is not RouteNode sourceFromNode || sourceSegment.OutV(latestVersion) is not RouteNode sourceToNode)
            {
                return Task.FromResult(
                     Result.Fail<ShortestPathBetweenRouteSegmentsResult>(new FindNearestRouteSegmentsError(FindNearestRouteSegmentsErrorCodes.INVALID_QUERY_ARGUMENT_ERROR_LOOKING_UP_SPECIFIED_ROUTE_NETWORK_ELEMENT_BY_ID, $"Error looking up route network nodes of segment with id: {sourceSegment.Id}"))
                 );
            }

            var destSegment = _routeNetworkState.GetRouteNetworkElement(query.DestRouteSegmentId) as RouteSegment;
            if (destSegment == null)
            {
                return Task.FromResult(
                     Result.Fail<ShortestPathBetweenRouteSegmentsResult>(new FindNearestRouteSegmentsError(FindNearestRouteSegmentsErrorCodes.INVALID_QUERY_ARGUMENT_ERROR_LOOKING_UP_SPECIFIED_ROUTE_NETWORK_ELEMENT_BY_ID, $"Error looking up route network segment with id: {query.DestRouteSegmentId}"))
                 );
            }

            if (destSegment.InV(latestVersion) is not RouteNode destFromNode || destSegment.OutV(latestVersion) is not RouteNode destToNode)
            {
                return Task.FromResult(
                     Result.Fail<ShortestPathBetweenRouteSegmentsResult>(new FindNearestRouteSegmentsError(FindNearestRouteSegmentsErrorCodes.INVALID_QUERY_ARGUMENT_ERROR_LOOKING_UP_SPECIFIED_ROUTE_NETWORK_ELEMENT_BY_ID, $"Error looking up route network nodes of segment with id: {destSegment.Id}"))
                 );
            }

            if (sourceSegment.Id == destSegment.Id)
            {
                return Task.FromResult(
                    Result.Ok<ShortestPathBetweenRouteSegmentsResult>(
                        new ShortestPathBetweenRouteSegmentsResult(new List<Guid> { sourceFromNode.Id, sourceSegment.Id, sourceToNode.Id }, new List<Guid> { sourceSegment.Id }, 0)
                    )
                );
            }

            var result = AStarShortestPath(sourceSegment, sourceFromNode, sourceToNode, destSegment, destFromNode, destToNode, latestVersion);

            if (result == null)
            {
                return Task.FromResult(Result.Fail<ShortestPathBetweenRouteSegmentsResult>(new FindNearestRouteSegmentsError(FindNearestRouteSegmentsErrorCodes.ERROR_REACHING_DESTINATION, $"Giving up finding path between segment with id: {sourceSegment.Id} and {destSegment.Id}"))
                );
            }

            return Task.FromResult(Result.Ok<ShortestPathBetweenRouteSegmentsResult>(result));
        }

        /// <summary>
        /// A* search directly on the in-memory route network graph, using segment length as cost
        /// and bird-fly distance as heuristic. Only the part of the network actually visited by
        /// the search is touched, so no need to scan the whole network for candidates.
        ///
        /// The search starts from both ends of the source segment and stops at whichever end of the
        /// dest segment is reached first, so the returned walk is the shortest one that includes
        /// both segments - e.g. a walk that has to pass through the source or dest segment.
        /// </summary>
        private static ShortestPathBetweenRouteSegmentsResult? AStarShortestPath(
            RouteSegment sourceSegment,
            RouteNode sourceFromNode,
            RouteNode sourceToNode,
            RouteSegment destSegment,
            RouteNode destFromNode,
            RouteNode destToNode,
            long version)
        {
            Stopwatch st = new Stopwatch();
            st.Start();

            double Heuristic(RouteNode node) =>
                Math.Min(node.Distance(destFromNode.X, destFromNode.Y), node.Distance(destToNode.X, destToNode.Y));

            var openSet = new PriorityQueue<RouteNode, double>();
            var closedSet = new HashSet<Guid>();
            var costSoFar = new Dictionary<Guid, double>();
            var cameFrom = new Dictionary<Guid, (RouteSegment Segment, RouteNode Node)>();

            foreach (var startNode in new[] { sourceFromNode, sourceToNode })
            {
                costSoFar[startNode.Id] = 0;
                openSet.Enqueue(startNode, Heuristic(startNode));
            }

            while (openSet.TryDequeue(out var currentNode, out _))
            {
                if (currentNode.Id == destFromNode.Id || currentNode.Id == destToNode.Id)
                {
                    var routeNetworkElementIds = new List<Guid>();
                    var routeSegmentIds = new List<Guid>();

                    // Walk is built in reverse: dest segment, path back to a source segment end, source segment.
                    routeNetworkElementIds.Add(currentNode.Id == destFromNode.Id ? destToNode.Id : destFromNode.Id);
                    routeNetworkElementIds.Add(destSegment.Id);
                    routeNetworkElementIds.Add(currentNode.Id);
                    routeSegmentIds.Add(destSegment.Id);

                    var nodeId = currentNode.Id;
                    while (cameFrom.TryGetValue(nodeId, out var prev))
                    {
                        routeNetworkElementIds.Add(prev.Segment.Id);
                        routeNetworkElementIds.Add(prev.Node.Id);
                        routeSegmentIds.Add(prev.Segment.Id);
                        nodeId = prev.Node.Id;
                    }

                    routeNetworkElementIds.Add(sourceSegment.Id);
                    routeNetworkElementIds.Add(nodeId == sourceFromNode.Id ? sourceToNode.Id : sourceFromNode.Id);
                    routeSegmentIds.Add(sourceSegment.Id);

                    routeNetworkElementIds.Reverse();
                    routeSegmentIds.Reverse();

                    st.Stop();

                    return new ShortestPathBetweenRouteSegmentsResult(routeNetworkElementIds, routeSegmentIds, st.ElapsedMilliseconds);
                }

                // The priority queue might contain stale duplicates of already processed nodes.
                if (!closedSet.Add(currentNode.Id))
                {
                    continue;
                }

                var currentCost = costSoFar[currentNode.Id];

                foreach (var neighbor in currentNode.NeighborElements(version))
                {
                    // Only use segment if it has never been deleted.
                    // The source and dest segments are always part of the walk, so they're never traversed by the search.
                    if (neighbor is not RouteSegment segment || segment.DeletionVersion != null || segment.Id == sourceSegment.Id || segment.Id == destSegment.Id)
                    {
                        continue;
                    }

                    var inNode = segment.InV(version);
                    var otherNode = (inNode.Id == currentNode.Id ? segment.OutV(version) : inNode) as RouteNode;

                    if (otherNode == null || closedSet.Contains(otherNode.Id))
                    {
                        continue;
                    }

                    var newCost = currentCost + segment.Length;

                    if (!costSoFar.TryGetValue(otherNode.Id, out var existingCost) || newCost < existingCost)
                    {
                        costSoFar[otherNode.Id] = newCost;
                        cameFrom[otherNode.Id] = (segment, currentNode);
                        openSet.Enqueue(otherNode, newCost + Heuristic(otherNode));
                    }
                }
            }

            return null;
        }
    }
}


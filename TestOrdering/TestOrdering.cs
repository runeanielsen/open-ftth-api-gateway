#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

// Shared between test projects as a linked file, so the orderers are compiled
// into each test assembly. Reference them from AssemblyInfo.cs using the test
// project's own assembly name, e.g.:
// [assembly: TestCaseOrderer("OpenFTTH.TestOrdering.TestCaseOrderer", "My.Tests")]
// [assembly: TestCollectionOrderer("OpenFTTH.TestOrdering.CollectionOrderer", "My.Tests")]
namespace OpenFTTH.TestOrdering
{
    /// <summary>
    /// Tests run in ascending order. Unattributed classes and methods get order 0.
    /// Ties keep the order xunit discovered them in.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OrderAttribute : Attribute
    {
        public OrderAttribute(int order) => Order = order;

        public int Order { get; }
    }

    /// <summary>
    /// Orders test methods within a test class by their <see cref="OrderAttribute"/>.
    /// </summary>
    public class TestCaseOrderer : ITestCaseOrderer
    {
        public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
            where TTestCase : ITestCase
        {
            return testCases.OrderBy(tc => Ordering.GetOrder(tc.TestMethod.Method.GetCustomAttributes(typeof(OrderAttribute))));
        }
    }

    /// <summary>
    /// Orders test collections by the <see cref="OrderAttribute"/> on the collection definition,
    /// or on the test class when the class is its own (default) collection.
    /// </summary>
    public class CollectionOrderer : ITestCollectionOrderer
    {
        public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections)
        {
            return testCollections.OrderBy(GetOrder);
        }

        private static int GetOrder(ITestCollection collection)
        {
            // Default collections are named "Test collection for <full class name>".
            var type = collection.CollectionDefinition
                ?? collection.TestAssembly.Assembly.GetType(
                    collection.DisplayName.Substring(collection.DisplayName.LastIndexOf(' ') + 1));

            return type is null ? 0 : Ordering.GetOrder(type.GetCustomAttributes(typeof(OrderAttribute)));
        }
    }

    internal static class Ordering
    {
        public static int GetOrder(IEnumerable<IAttributeInfo> attributes)
        {
            var attribute = attributes.FirstOrDefault();
            return attribute is null ? 0 : attribute.GetNamedArgument<int>(nameof(OrderAttribute.Order));
        }
    }
}

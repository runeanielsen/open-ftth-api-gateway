#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit.Sdk;
using Xunit.v3;

// Shared between test projects as a linked file. Register it in AssemblyInfo.cs:
// [assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly, DisableTestParallelization = true)]
// [assembly: TestClassOrderer(typeof(OpenFTTH.TestOrdering.TestClassOrderer))]
// [assembly: TestMethodOrderer(typeof(OpenFTTH.TestOrdering.TestMethodOrderer))]
// All test classes then share one collection, so the class orderer controls the order across the assembly.
namespace OpenFTTH.TestOrdering
{
    /// <summary>
    /// Tests run in ascending order. Unattributed classes and methods get order 0.
    /// Ties are broken by name, so the order is the same on every run.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public sealed class OrderAttribute : Attribute
    {
        public OrderAttribute(int order) => Order = order;

        public int Order { get; }
    }

    /// <summary>
    /// Orders test classes by their <see cref="OrderAttribute"/>.
    /// </summary>
    public class TestClassOrderer : ITestClassOrderer
    {
        public IReadOnlyCollection<TTestClass> OrderTestClasses<TTestClass>(IReadOnlyCollection<TTestClass> testClasses)
            where TTestClass : notnull, ITestClass
        {
            return testClasses
                .OrderBy(tc => GetOrder(tc))
                .ThenBy(tc => tc.TestClassName, StringComparer.Ordinal)
                .ToList();
        }

        private static int GetOrder(ITestClass testClass) =>
            testClass is IXunitTestClass xunitTestClass
                ? xunitTestClass.Class.GetCustomAttribute<OrderAttribute>()?.Order ?? 0
                : 0;
    }

    /// <summary>
    /// Orders test methods within a test class by their <see cref="OrderAttribute"/>.
    /// </summary>
    public class TestMethodOrderer : ITestMethodOrderer
    {
        public IReadOnlyCollection<TTestMethod> OrderTestMethods<TTestMethod>(IReadOnlyCollection<TTestMethod> testMethods)
            where TTestMethod : notnull, ITestMethod
        {
            return testMethods
                .OrderBy(tm => GetOrder(tm))
                .ThenBy(tm => tm.MethodName, StringComparer.Ordinal)
                .ToList();
        }

        private static int GetOrder(ITestMethod testMethod) =>
            testMethod is IXunitTestMethod xunitTestMethod
                ? xunitTestMethod.Method.GetCustomAttribute<OrderAttribute>()?.Order ?? 0
                : 0;
    }
}

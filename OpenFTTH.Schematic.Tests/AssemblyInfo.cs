using Xunit;
//Optional
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
//Optional
[assembly: TestClassOrderer(typeof(OpenFTTH.TestOrdering.TestClassOrderer))]
//Optional
[assembly: TestMethodOrderer(typeof(OpenFTTH.TestOrdering.TestMethodOrderer))]

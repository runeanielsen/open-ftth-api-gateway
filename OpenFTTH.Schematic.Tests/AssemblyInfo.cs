using Xunit;
//Optional
[assembly: CollectionBehavior(DisableTestParallelization = true)]
//Optional
[assembly: TestCaseOrderer("OpenFTTH.TestOrdering.TestCaseOrderer", "OpenFTTH.Schematic.Tests")]
//Optional
[assembly: TestCollectionOrderer("OpenFTTH.TestOrdering.CollectionOrderer", "OpenFTTH.Schematic.Tests")]

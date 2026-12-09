using Xunit;
//Optional
[assembly: CollectionBehavior(DisableTestParallelization = true)]
//Optional
[assembly: TestCaseOrderer("OpenFTTH.TestOrdering.TestCaseOrderer", "OpenFTTH.UtilityGraphService.Tests")]
//Optional
[assembly: TestCollectionOrderer("OpenFTTH.TestOrdering.CollectionOrderer", "OpenFTTH.UtilityGraphService.Tests")]
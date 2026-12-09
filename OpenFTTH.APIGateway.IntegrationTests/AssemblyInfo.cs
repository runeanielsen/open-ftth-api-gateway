using Xunit;
//Optional
[assembly: CollectionBehavior(DisableTestParallelization = true)]
//Optional
[assembly: TestCaseOrderer("OpenFTTH.TestOrdering.TestCaseOrderer", "OpenFTTH.APIGateway.IntegrationTests")]
//Optional
[assembly: TestCollectionOrderer("OpenFTTH.TestOrdering.CollectionOrderer", "OpenFTTH.APIGateway.IntegrationTests")]
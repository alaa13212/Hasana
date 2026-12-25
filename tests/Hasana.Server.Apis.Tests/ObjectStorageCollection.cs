namespace Hasana.Server.Apis.Tests;

/// <summary>The tests that need object storage, so a run without them starts none.</summary>
[CollectionDefinition]
public sealed class ObjectStorageCollection : ICollectionFixture<ObjectStorageContainers>;

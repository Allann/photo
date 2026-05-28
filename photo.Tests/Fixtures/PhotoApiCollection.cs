using Xunit;

namespace photo.Tests.Fixtures;

[CollectionDefinition(Name)]
public sealed class PhotoApiCollection : ICollectionFixture<PhotoApiFactory>
{
    public const string Name = "PhotoApi";
}

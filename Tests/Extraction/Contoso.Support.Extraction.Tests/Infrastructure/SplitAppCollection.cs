namespace Contoso.Support.Extraction.Tests.Infrastructure;

/// <summary>
/// Every test class shares one running application, so the containers and the four hosts start once and
/// the classes run one after another.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SplitAppCollection : ICollectionFixture<SplitAppFixture>
{
    /// <summary>The collection's name.</summary>
    public const string Name = "The split application";
}

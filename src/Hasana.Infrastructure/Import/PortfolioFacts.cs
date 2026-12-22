using System.Text.Json.Nodes;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What Asana holds of a portfolio to make: the crawled portfolio, its record, the items it lists and who shares it.</summary>
internal sealed record PortfolioFacts(AsanaPortfolio Asana, JsonObject Record, IReadOnlyList<JsonObject> Items, IReadOnlyList<PortfolioShare> Shares)
{
    private const string PUBLIC = "public_to_domain";

    public string Name => Record["name"].AsName(DisplayName.MAX_LENGTH) is { Length: > 0 } name ? name : Asana.Name.AsPlainName(DisplayName.MAX_LENGTH);

    /// <summary>Public only when Asana says everyone in its workspace may see the portfolio.</summary>
    public ItemVisibility Visibility => Record["privacy_setting"].AsText() is { } setting
        ? setting == PUBLIC ? ItemVisibility.Public : ItemVisibility.Private
        : Record["public"].AsFlag() ?? false ? ItemVisibility.Public : ItemVisibility.Private;
}

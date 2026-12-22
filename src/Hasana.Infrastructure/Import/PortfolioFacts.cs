using System.Text.Json.Nodes;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>What Asana holds of a portfolio to make: its record, the items it lists and who shares it.</summary>
internal sealed record PortfolioFacts(JsonObject Record, IReadOnlyList<JsonObject> Items, IReadOnlyList<PortfolioShare> Shares)
{
    private const string PUBLIC = "public_to_domain";

    /// <summary>The records of the projects and portfolios among <see cref="Items" /> that the load brought in, by their Asana ids; none for a portfolio with no custom fields.</summary>
    public required IReadOnlyDictionary<string, JsonObject> ItemRecords { get; init; }

    /// <summary>Public only when Asana says everyone in its workspace may see the portfolio.</summary>
    public ItemVisibility Visibility => Record["privacy_setting"].AsText() is { } setting
        ? setting == PUBLIC ? ItemVisibility.Public : ItemVisibility.Private
        : Record["public"].AsFlag() ?? false ? ItemVisibility.Public : ItemVisibility.Private;
}

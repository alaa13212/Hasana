using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One way to go that a round of a Decision request offers, with what it costs.</summary>
[Index(nameof(RoundId))]
public sealed class DecisionOption : IWorkRecord, ISearchable
{
    public const int MAX_NAME_LENGTH = 200;

    public const int MAX_TRADE_OFF_LENGTH = 1_000;

    public long Id { get; set; }

    public long RoundId { get; set; }

    /// <summary>The place of the option among its round's, counting from 1.</summary>
    public int Position { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>What picking it gives up; empty when not said.</summary>
    [StringLength(MAX_TRADE_OFF_LENGTH)] public string TradeOff { get; set; } = string.Empty;

    /// <summary>Whether the decider picked it.</summary>
    public bool IsChosen { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public DecisionRound Round { get; set; } = null!;

    /// <summary>Folds the name and trade-off into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name, TradeOff);
}

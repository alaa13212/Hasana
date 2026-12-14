using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>One way to go that a round of a Decision request offers, with what it costs.</summary>
[Index(nameof(RoundId))]
public sealed class DecisionOption : IWorkRecord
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

    public DecisionRound Round { get; set; } = null!;
}

using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>What one person says to a question or follow-up of a Wizard round, or to one row of it: an option, an order, words or a number, or only a note.</summary>
public sealed record WizardReply(string QuestionId, string? LineId = null)
{
    /// <summary>The label of the option picked, or of the one left at the end of a bracket.</summary>
    public string? Choice { get; init; }

    /// <summary>The answer in the person's own words.</summary>
    public string? Typed { get; init; }

    public decimal? Number { get; init; }

    /// <summary>The labels of the options of a ranking, best first.</summary>
    public IReadOnlyList<string>? Order { get; init; }

    /// <summary>The winners of the matches of a bracket played so far, in order.</summary>
    public IReadOnlyList<string> Winners { get; init; } = [];

    public string Note { get; init; } = string.Empty;

    /// <summary>Whether the person's Agent said it, and they have not changed it since.</summary>
    public bool IsByAgent { get; init; }

    public bool IsAnswered => Choice is not null || Typed is not null || Number is not null || Order is not null;

    /// <summary>Whether it says nothing at all.</summary>
    public bool IsEmpty => !IsAnswered && Winners.Count == 0 && Note.Length == 0;

    /// <summary>The answer as text; null for an order or only a note.</summary>
    public string? Words => Choice ?? Typed ?? Number?.ToInvariantString();

    /// <summary>The same answer with <paramref name="note" />; a blank one is none.</summary>
    public WizardReply Noting(string note) => this with { Note = string.IsNullOrWhiteSpace(note) ? string.Empty : note };

    /// <summary>Whether it says the same as <paramref name="other" />, whoever of the person and their Agent said either.</summary>
    public bool SaysSameAs(WizardReply other) => this with { IsByAgent = other.IsByAgent } == other;

    public bool Equals(WizardReply? other) => other is not null
                                              && (QuestionId, LineId, Choice, Typed, Number, Note, IsByAgent) == (other.QuestionId, other.LineId, other.Choice, other.Typed, other.Number, other.Note, other.IsByAgent)
                                              && (Order is null) == (other.Order is null)
                                              && (Order ?? []).SequenceEqual(other.Order ?? [])
                                              && Winners.SequenceEqual(other.Winners);

    public override int GetHashCode() => HashCode.Combine(QuestionId, LineId, Choice, Typed, Number, Note, Order?.Count, Winners.Count);
}

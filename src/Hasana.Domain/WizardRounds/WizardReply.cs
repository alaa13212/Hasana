using Hasana.Domain.Extensions;

namespace Hasana.Domain.WizardRounds;

/// <summary>What one person says to a question or follow-up of a Wizard round, or to one row of it: an option, words or a number, or only a note.</summary>
public sealed record WizardReply(string QuestionId, string? LineId = null)
{
    /// <summary>The label of the option picked.</summary>
    public string? Choice { get; init; }

    /// <summary>The answer in the person's own words.</summary>
    public string? Typed { get; init; }

    public decimal? Number { get; init; }

    public string Note { get; init; } = string.Empty;

    public bool IsAnswered => Choice is not null || Typed is not null || Number is not null;

    /// <summary>Whether it says nothing at all.</summary>
    public bool IsEmpty => !IsAnswered && Note.Length == 0;

    /// <summary>The answer as text; null for only a note.</summary>
    public string? Words => Choice ?? Typed ?? Number?.ToInvariantString();

    /// <summary>The same answer with <paramref name="note" />; a blank one is none.</summary>
    public WizardReply Noting(string note) => this with { Note = string.IsNullOrWhiteSpace(note) ? string.Empty : note };
}

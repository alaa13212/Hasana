using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>A Wizard round, the attachment with <paramref name="AttachmentId" />, as its task shows it.</summary>
public sealed record WizardRoundSummary(long AttachmentId, string Title)
{
    /// <summary>How many questions it asks.</summary>
    public int Total { get; init; }

    /// <summary>Everyone who has begun, the first to begin first.</summary>
    public IReadOnlyList<WizardProgress> People { get; init; } = [];

    /// <summary>The summary of <paramref name="round" />, which <paramref name="file" /> holds.</summary>
    public static WizardRoundSummary Of(Attachment file, WizardRound round) => new(file.Id, round.Title) { Total = round.Questions.Count };

    /// <summary>The summary with <paramref name="people" /> as those who have begun.</summary>
    public WizardRoundSummary BegunBy(IEnumerable<WizardProgress> people) => this with { People = people.ToList() };
}

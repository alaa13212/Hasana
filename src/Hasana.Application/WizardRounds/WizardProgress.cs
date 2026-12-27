using Hasana.Application.People;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>How far one person is with a Wizard round.</summary>
public sealed record WizardProgress(PersonSummary Person)
{
    /// <summary>How many questions they answered: as saved, or in their answers file for another person who finished.</summary>
    public int Answered { get; init; }

    /// <summary>When they last finished; null before that.</summary>
    public DateTimeOffset? FinishedAt { get; init; }

    /// <summary>Whether their Agent finished for them.</summary>
    public bool IsFinishedByAgent { get; init; }

    /// <summary>Whether they have an answer or a note saved, or finished, even with everything open.</summary>
    public bool HasBegun { get; init; }

    /// <summary>The id of the attachment that is their answers file; null before they finish.</summary>
    public long? FileId { get; init; }

    /// <summary>Whether they are asked to answer it.</summary>
    public bool IsAsked { get; init; }

    /// <summary>Whether they are the caller.</summary>
    public bool IsMine { get; init; }

    /// <summary>Whether the caller changed answers after finishing; false for another person.</summary>
    public bool IsChangedSince { get; init; }

    /// <summary>How far the person of <paramref name="set" />, who finished with <paramref name="file" /> or not yet, is to other people.</summary>
    public static WizardProgress Of(WizardAnswerSet set, WizardAnswersFile? file) =>
        new(PersonSummary.From(set.Person))
        {
            Answered = file?.Answered ?? set.Answered,
            FinishedAt = file?.Attachment.AddedAt,
            IsFinishedByAgent = file?.IsByAgent == true,
            FileId = file?.AttachmentId,
        };

    /// <summary>As <see cref="Of" />, to the person themselves.</summary>
    public static WizardProgress OfMine(WizardAnswerSet set, WizardAnswersFile? file) => Of(set, file) with { Answered = set.Answered, IsMine = true, IsChangedSince = set.IsChangedSince };

    /// <summary>The progress of <paramref name="person" /> before they answer anything.</summary>
    public static WizardProgress NotBegun(PersonSummary person) => new(person);

    /// <summary>The progress of someone who has an answer or a note saved when <paramref name="hasSaved" />.</summary>
    public WizardProgress Begun(bool hasSaved) => this with { HasBegun = hasSaved || FinishedAt is not null };

    /// <summary>The progress of someone who is asked to answer when <paramref name="isAsked" />.</summary>
    public WizardProgress Asked(bool isAsked) => this with { IsAsked = isAsked };
}

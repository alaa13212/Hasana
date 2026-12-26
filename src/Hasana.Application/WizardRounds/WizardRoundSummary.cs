using Hasana.Application.People;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>A Wizard round, the attachment with <paramref name="AttachmentId" />, as its task shows it.</summary>
public sealed record WizardRoundSummary(long AttachmentId, string Title)
{
    /// <summary>How many questions it asks.</summary>
    public int Total { get; init; }

    /// <summary>Whether it takes no answers: someone closed it, or its task is closed.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Whether the caller may close or reopen it, and change who is asked while it is open.</summary>
    public bool CanChange { get; init; }

    /// <summary>Everyone asked to answer it, by name, then everyone else who has begun, the first to begin first.</summary>
    public IReadOnlyList<WizardProgress> People { get; init; } = [];

    /// <summary>Whether nobody is left to wait for: everyone asked has finished or, with nobody asked, someone has.</summary>
    public bool IsFinished => People.Any(person => person.IsAsked)
        ? People.All(person => !person.IsAsked || person.FinishedAt is not null)
        : People.Any(person => person.FinishedAt is not null);

    /// <summary>The summary of <paramref name="round" />, which <paramref name="file" /> holds.</summary>
    public static WizardRoundSummary Of(Attachment file, WizardRound round) => new(file.Id, round.Title) { Total = round.Questions.Count };

    /// <summary>The summary with <paramref name="person" /> asked to answer when <paramref name="isAsked" />, else no longer asked.</summary>
    public WizardRoundSummary Asking(PersonSummary person, bool isAsked)
    {
        WizardProgress progress = (People.FirstOrDefault(known => known.Person.Id == person.Id) ?? WizardProgress.NotBegun(person)).Asked(isAsked);
        List<WizardProgress> others = People.Where(known => known.Person.Id != person.Id).ToList();
        return this with
        {
            People =
            [
                .. others.Where(known => known.IsAsked).Concat(isAsked ? [progress] : []).OrderBy(known => known.Person.Name, StringComparer.CurrentCultureIgnoreCase),
                .. others.Where(known => !known.IsAsked),
                .. !isAsked && progress.HasBegun ? [progress] : Array.Empty<WizardProgress>(),
            ],
        };
    }

    /// <summary>The summary once someone closed the round, or reopened it.</summary>
    public WizardRoundSummary Closed(bool isClosed) => this with { IsClosed = isClosed };

    /// <summary>The summary with what <paramref name="readout" /> read beside the file.</summary>
    public WizardRoundSummary With(WizardRoundReadout readout) => this with { IsClosed = readout.IsClosed, CanChange = readout.CanChange, People = readout.People };
}

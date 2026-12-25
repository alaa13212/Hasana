using Hasana.Application.People;
using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>A JSON file as the viewer shows it: a Wizard round to answer, an answers file to read, or neither, with the reason when it looks like a round.</summary>
public sealed record WizardFileView(WizardRound? Round, WizardReading? Answers, WizardProblem? Problem)
{
    /// <summary>Whether the round takes no answers: someone closed it, or its task is closed.</summary>
    public bool IsClosed { get; init; }

    /// <summary>The caller's own answers to the round.</summary>
    public IReadOnlyList<WizardReply> Replies { get; init; } = [];

    /// <summary>How far the caller is with the round; null before they begin.</summary>
    public WizardProgress? Mine { get; init; }

    /// <summary>Whose answers the file holds, marked when their Agent finished them; null for a file Hasana did not write.</summary>
    public PersonSummary? AnsweredBy { get; init; }

    /// <summary>When they finished; null for a file Hasana did not write.</summary>
    public DateTimeOffset? AnsweredAt { get; init; }

    /// <summary>The view of <paramref name="attachment" />, which holds <paramref name="file" />.</summary>
    public static WizardFileView Of(Attachment attachment, WizardFile file)
    {
        if (file.Round is not null && !attachment.IsOnTaskItself)
            return new WizardFileView(null, null, new WizardProblem(WizardProblemKind.NotOnTask));

        bool isWrittenHere = attachment.Answers is not null;
        return new WizardFileView(file.Round, file.Answers, file.Problem)
        {
            AnsweredBy = isWrittenHere ? PersonSummary.Of(attachment.AddedBy!, attachment.Answers!.IsByAgent) : null,
            AnsweredAt = isWrittenHere ? attachment.AddedAt : null,
        };
    }

    /// <summary>The view with the caller's own <paramref name="replies" />, which are as far as <paramref name="mine" />.</summary>
    public WizardFileView AnsweredSoFar(WizardReplies replies, WizardProgress mine) => this with { Replies = replies.All.ToList(), Mine = mine };

    /// <summary>The view of a round that takes no answers when <paramref name="isClosed" />.</summary>
    public WizardFileView Closed(bool isClosed) => this with { IsClosed = isClosed };
}

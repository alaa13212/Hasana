using Hasana.Application.Drafts;
using Hasana.Domain.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>What an editor without files or links holds: a text and, for a Status update, what goes with it.</summary>
public sealed record DraftContent(string Text, DraftUpdateView? Update = null)
{
    /// <summary>The content of <paramref name="draft" />.</summary>
    public static DraftContent Of(DraftView draft) => new(draft.Text, draft.Update);

    /// <summary>What <paramref name="typed" /> holds beyond <paramref name="sent" />, all of it when it no longer starts so.</summary>
    public static string TypedSince(string typed, string sent) =>
        typed == sent ? string.Empty : typed.StartsWith(sent, StringComparison.Ordinal) ? typed[sent.Length..].TrimStart() : typed;

    /// <summary>What saving this as a draft in <paramref name="place" /> asks.</summary>
    public SaveDraftForm ToForm(DraftPlace place) => new()
    {
        Place = place,
        Text = Text,
        Update = Update is null ? null : new DraftUpdateForm { Value = Update.Value, GoalStatus = Update.GoalStatus, Title = Update.Title, NextSteps = Update.NextSteps },
    };
}

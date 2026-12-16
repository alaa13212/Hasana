using Hasana.Application.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>An editor kept as a draft: which one, what it holds now, how to fill or empty it and how to draw it again.</summary>
internal sealed record DraftEditor(DraftQuery Query, Func<SaveDraftForm> Snapshot, Action<DraftView> Show, Action Empty, Func<Task> Changed);

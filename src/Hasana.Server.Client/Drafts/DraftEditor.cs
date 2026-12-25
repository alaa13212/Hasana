using Hasana.Application.Drafts;
using Hasana.Domain.Drafts;

namespace Hasana.Server.Client.Drafts;

/// <summary>An editor kept as a draft: the place it is written in, what it holds now, how to fill or empty it and how to draw it again.</summary>
public sealed record DraftEditor(DraftPlace Place, Func<SaveDraftForm> Snapshot, Action<DraftView> Show, Action Empty, Func<Task> Changed);

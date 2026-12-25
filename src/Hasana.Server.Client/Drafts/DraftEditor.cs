namespace Hasana.Server.Client.Drafts;

/// <summary>An editor kept as a draft: what it holds now, how to fill or empty it and how to draw it again.</summary>
public sealed record DraftEditor<TForm, TView>(Func<TForm> Snapshot, Action<TView> Show, Action Empty, Func<Task> Changed);

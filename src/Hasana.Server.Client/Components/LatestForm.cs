namespace Hasana.Server.Client.Components;

/// <summary>How a Form being filled in is read again, told from the one that shows, and taken over with the answers given so far.</summary>
public readonly record struct LatestForm<TForm>(Func<Task<TForm>> ReadAsync, Func<TForm, bool> IsChanged, Action<TForm> Take);

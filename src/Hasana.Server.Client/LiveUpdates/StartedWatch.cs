namespace Hasana.Server.Client.LiveUpdates;

/// <summary>A watch that a component started.</summary>
/// <param name="Watch">Completes with the watch, whose disposal ends it, once Hasana has taken it in.</param>
/// <param name="Ready">Completes when the component may read what it shows: at once while there is no live connection.</param>
public readonly record struct StartedWatch(Task<IAsyncDisposable> Watch, Task Ready);

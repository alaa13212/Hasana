namespace Hasana.RemoteService;

/// <summary>What a remote call returned.</summary>
/// <param name="Json">The UTF-8 text the server sent it as; null when it is not at hand.</param>
public readonly record struct RemoteAnswer<TResult>(TResult Value, ReadOnlyMemory<byte>? Json);

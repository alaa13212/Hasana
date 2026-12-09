namespace Hasana.Server.Apis.Tests;

/// <summary>The first greeting a server's <see cref="GreetingHandler" /> received.</summary>
public sealed class GreetingInbox
{
    public TaskCompletionSource<string> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether the handler throws after receiving a greeting.</summary>
    public bool ShouldFail { get; init; }
}

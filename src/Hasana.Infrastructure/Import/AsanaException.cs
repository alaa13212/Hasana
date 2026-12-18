namespace Hasana.Infrastructure.Import;

/// <summary>Asana did not give what was asked for.</summary>
internal sealed class AsanaException(AsanaFault fault, string message, Exception? inner = null) : Exception(message, inner)
{
    public AsanaFault Fault { get; } = fault;

    /// <summary>How long Asana asked to be left alone, for <see cref="AsanaFault.Limited" />.</summary>
    public TimeSpan RetryAfter { get; init; }
}

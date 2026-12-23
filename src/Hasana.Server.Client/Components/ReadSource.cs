namespace Hasana.Server.Client.Components;

/// <summary>What a component reads its data for: the read its parent handed down, and whatever else the data depends on.</summary>
public sealed class ReadSource(object handedDown, params object?[] inputs)
{
    private readonly object _handedDown = handedDown;
    private readonly object?[] _inputs = inputs;

    /// <summary>Whether <paramref name="other" /> is the very same read with equal inputs.</summary>
    public bool IsSameAs(ReadSource? other) =>
        other is not null && ReferenceEquals(_handedDown, other._handedDown) && _inputs.SequenceEqual(other._inputs);
}

using System.Runtime.CompilerServices;

namespace Hasana.Server.Client.Components;

/// <summary>What a component reads its data for: the read its parent handed down, and whatever else the data depends on. Two are equal when they are the very same read with equal inputs.</summary>
public sealed class ReadSource(object handedDown, params object?[] inputs) : IEquatable<ReadSource>
{
    private readonly object _handedDown = handedDown;
    private readonly object?[] _inputs = inputs;

    public bool Equals(ReadSource? other) =>
        other is not null && ReferenceEquals(_handedDown, other._handedDown) && _inputs.SequenceEqual(other._inputs);

    public override bool Equals(object? obj) => Equals(obj as ReadSource);

    public override int GetHashCode() => RuntimeHelpers.GetHashCode(_handedDown);
}

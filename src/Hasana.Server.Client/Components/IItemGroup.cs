namespace Hasana.Server.Client.Components;

/// <summary>Items that share what a list is grouped by, as the heading over them names and counts them.</summary>
public interface IItemGroup
{
    /// <summary>The words that name the group.</summary>
    string Text { get; }

    /// <summary>Whether a person typed the words that name the group.</summary>
    bool IsTyped { get; }

    /// <summary>How many items the group holds.</summary>
    int Count { get; }
}

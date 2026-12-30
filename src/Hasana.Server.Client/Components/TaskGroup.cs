using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>The tasks of a section that share what a List or Board groups by, in their order.</summary>
/// <param name="Key">What tells the group from the others of its section, the same in every section.</param>
/// <param name="IsTyped">Whether a person typed the words that name the group.</param>
public sealed record TaskGroup(string Key, string Text, bool IsTyped, IReadOnlyList<TaskRow> Tasks) : IItemGroup
{
    public int Count => Tasks.Count;
}

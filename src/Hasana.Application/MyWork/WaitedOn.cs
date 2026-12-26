namespace Hasana.Application.MyWork;

/// <summary>A person, a team or a task that a task waits on, by its name; null for a task the reader may not read.</summary>
/// <param name="TaskId">The id of the task; null for a person, a team and a task the reader may not read.</param>
public sealed record WaitedOn(string? Name, long? TaskId = null)
{
    /// <summary>What has <paramref name="name" />, with the id of the task it is, null for a person or a team; an id never shows without a name.</summary>
    public static WaitedOn Of(string? name, long? taskId) => new(name, name is null ? null : taskId);
}

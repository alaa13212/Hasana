using Hasana.Domain.Activity;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task to add to a project: its name, and the entry its history starts with.</summary>
internal readonly record struct NewTask(long ProjectId, string Name, ActivityChange Made)
{
    /// <summary>The section it goes in; null for none.</summary>
    public long? SectionId { get; init; }

    /// <summary>Whether it is an Outside request.</summary>
    public bool IsOutside { get; init; }
}

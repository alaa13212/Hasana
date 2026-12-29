namespace Hasana.Application.Projects;

/// <summary>A project's top-level tasks counted, whoever may read them.</summary>
public readonly record struct ProjectTally(int TaskCount, int CompletedTaskCount);

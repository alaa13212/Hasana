namespace Hasana.Infrastructure.Agents;

/// <summary>A page of a project's tasks an agent asks for: the project, a section of it if any, and how many tasks come before the page.</summary>
internal readonly record struct ProjectTaskPage(long ProjectId, long? SectionId, int Offset);

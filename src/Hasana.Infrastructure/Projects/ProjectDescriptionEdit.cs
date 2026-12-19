namespace Hasana.Infrastructure.Projects;

/// <summary>The description of the project with <paramref name="ProjectId" /> changing from <paramref name="Before" /> to <paramref name="After" />.</summary>
internal readonly record struct ProjectDescriptionEdit(long ProjectId, string Before, string After);

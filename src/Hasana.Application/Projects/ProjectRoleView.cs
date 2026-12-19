using Hasana.Application.People;

namespace Hasana.Application.Projects;

/// <summary>A person and the label of their Project role.</summary>
public sealed record ProjectRoleView(PersonSummary Person, string Label);

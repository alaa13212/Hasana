using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>A project and the project template it is kept as or made from, with what the things of one are called in the other.</summary>
internal readonly record struct SetupCarry(Project Project, ProjectTemplate Template, SetupIds Ids);

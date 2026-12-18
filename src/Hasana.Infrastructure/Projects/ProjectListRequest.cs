using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Projects;

/// <summary>What reading a project's List asks: the project, the query on its List and what the reader may read.</summary>
internal sealed record ProjectListRequest(Project Project, ProjectQuery Query, ReadScope Scope);

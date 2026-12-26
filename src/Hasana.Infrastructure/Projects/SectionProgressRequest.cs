using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>A project, its sections in order, and the working day their progress is read on.</summary>
internal sealed record SectionProgressRequest(Project Project, IReadOnlyList<SectionHeading> Sections, DateOnly Today);

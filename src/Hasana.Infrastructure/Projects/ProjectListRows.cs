using Hasana.Application.Sections;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>What the list of a project shows everyone who may read the project: its sections, its rows without their Likes, which show each reader their own, and its Section progress, empty when not asked for.</summary>
internal sealed record ProjectListRows(IReadOnlyList<SectionHeading> Sections, IReadOnlyList<GroupedTaskRow> Rows, IReadOnlyList<SectionProgress> Progress);

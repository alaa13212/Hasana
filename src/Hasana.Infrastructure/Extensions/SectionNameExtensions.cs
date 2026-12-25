using Hasana.Application.Agents;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class SectionNameExtensions
{
    /// <summary>The sections of the project with <paramref name="projectId" /> in order, by id and name.</summary>
    public static async Task<IReadOnlyList<AgentNamed>> ReadSectionNamesAsync(this HasanaDbContext db, long projectId, CancellationToken cancellationToken) =>
        await db.Sections.Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(section => new AgentNamed(section.Id, section.Name)).ToListAsync(cancellationToken);
}

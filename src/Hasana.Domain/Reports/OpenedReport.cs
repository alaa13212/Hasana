using System.Linq.Expressions;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reports;

/// <summary>When a person last opened the Report of a team, project or portfolio.</summary>
[Index(nameof(PersonId), nameof(TeamId), IsUnique = true)]
[Index(nameof(PersonId), nameof(ProjectId), IsUnique = true)]
[Index(nameof(PersonId), nameof(PortfolioId), IsUnique = true)]
public sealed class OpenedReport
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>The id of the team; null when the Report is on no team.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the project; null when the Report is on no project.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio; null when the Report is on no portfolio.</summary>
    public long? PortfolioId { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public Person Person { get; set; } = null!;

    public Team? Team { get; set; }

    public Project? Project { get; set; }

    public Portfolio? Portfolio { get; set; }

    /// <summary>Whether a row is that of the person with <paramref name="personId" /> and <paramref name="subject" />.</summary>
    public static Expression<Func<OpenedReport, bool>> IsOf(long personId, ReportSubject subject)
    {
        long? teamId = subject.TeamId;
        long? projectId = subject.ProjectId;
        long? portfolioId = subject.PortfolioId;
        return opened => opened.PersonId == personId && opened.TeamId == teamId && opened.ProjectId == projectId && opened.PortfolioId == portfolioId;
    }
}

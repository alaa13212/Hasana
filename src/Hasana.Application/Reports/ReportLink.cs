using System.Linq.Expressions;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Reports;
using Hasana.Domain.Teams;

namespace Hasana.Application.Reports;

/// <summary>A Report the caller may open.</summary>
/// <param name="TeamName">The name of the owning team, or of the team above a team; null for a team at the top of the tree.</param>
public sealed record ReportLink(ReportSubject Subject, string Name, string? TeamName)
{
    /// <summary>The link to a team's Report, as the database reads it.</summary>
    public static readonly Expression<Func<Team, ReportLink>> FROM_TEAM = team =>
        new ReportLink(new ReportSubject(ReportSubjectKind.Team, team.Id), team.Name, team.Parent == null ? null : team.Parent.Name);

    /// <summary>The link to a project's Report, as the database reads it.</summary>
    public static readonly Expression<Func<Project, ReportLink>> FROM_PROJECT = project =>
        new ReportLink(new ReportSubject(ReportSubjectKind.Project, project.Id), project.Name, project.Team.Name);

    /// <summary>The link to a portfolio's Report, as the database reads it.</summary>
    public static readonly Expression<Func<Portfolio, ReportLink>> FROM_PORTFOLIO = portfolio =>
        new ReportLink(new ReportSubject(ReportSubjectKind.Portfolio, portfolio.Id), portfolio.Name, portfolio.Team.Name);

    /// <summary>The link to a Report a person opened, as the database reads it.</summary>
    public static readonly Expression<Func<OpenedReport, ReportLink>> FROM_OPENED = opened =>
        opened.Team != null ? new ReportLink(new ReportSubject(ReportSubjectKind.Team, opened.Team.Id), opened.Team.Name, opened.Team.Parent == null ? null : opened.Team.Parent.Name)
        : opened.Project != null ? new ReportLink(new ReportSubject(ReportSubjectKind.Project, opened.Project.Id), opened.Project.Name, opened.Project.Team.Name)
        : new ReportLink(new ReportSubject(ReportSubjectKind.Portfolio, opened.Portfolio!.Id), opened.Portfolio.Name, opened.Portfolio.Team.Name);
}

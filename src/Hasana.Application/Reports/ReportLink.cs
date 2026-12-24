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
    public static readonly Expression<Func<OpenedReport, ReportLink>> FROM_OPENED = FromOpened();

    private static Expression<Func<OpenedReport, ReportLink>> FromOpened()
    {
        ParameterExpression opened = Expression.Parameter(typeof(OpenedReport), "opened");
        MemberExpression team = Expression.Property(opened, nameof(OpenedReport.Team));
        MemberExpression project = Expression.Property(opened, nameof(OpenedReport.Project));
        Expression onProjectOrPortfolio = Expression.Condition(IsSet(project), Expression.Invoke(FROM_PROJECT, project),
            Expression.Invoke(FROM_PORTFOLIO, Expression.Property(opened, nameof(OpenedReport.Portfolio))));
        return Expression.Lambda<Func<OpenedReport, ReportLink>>(Expression.Condition(IsSet(team), Expression.Invoke(FROM_TEAM, team), onProjectOrPortfolio), opened);
    }

    private static BinaryExpression IsSet(MemberExpression item) => Expression.NotEqual(item, Expression.Constant(null, item.Type));
}

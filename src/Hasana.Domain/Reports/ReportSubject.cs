namespace Hasana.Domain.Reports;

/// <summary>A team, project or portfolio that has a Report.</summary>
public readonly record struct ReportSubject(ReportSubjectKind Kind, long Id)
{
    /// <summary>The id of the team; null when the subject is no team.</summary>
    public long? TeamId => Kind == ReportSubjectKind.Team ? Id : null;

    /// <summary>The id of the project; null when the subject is no project.</summary>
    public long? ProjectId => Kind == ReportSubjectKind.Project ? Id : null;

    /// <summary>The id of the portfolio; null when the subject is no portfolio.</summary>
    public long? PortfolioId => Kind == ReportSubjectKind.Portfolio ? Id : null;
}

namespace Hasana.Domain.Reports;

/// <summary>What kind of item a Report is on, beside a person's own.</summary>
public enum ReportSubjectKind
{
    /// <summary>A team with the teams below it.</summary>
    Team,

    Project,

    /// <summary>A portfolio with the portfolios nested in it.</summary>
    Portfolio,
}

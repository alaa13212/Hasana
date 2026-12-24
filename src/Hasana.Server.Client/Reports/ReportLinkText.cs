using System.Globalization;
using Hasana.Application.Projects;
using Hasana.Application.Reports;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reports;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Reports;

/// <summary>Where a listed Report opens and the words that tell what it is on.</summary>
internal static class ReportLinkText
{
    extension(ReportLink report)
    {
        /// <summary>The address of the Report.</summary>
        public string Path => report.Subject.Kind switch
        {
            ReportSubjectKind.Team => TeamReportPage.PathOf(report.Subject.Id),
            ReportSubjectKind.Project => ProjectLink.ReportPathOf(report.Subject.Id),
            _ => PortfolioReportPage.PathOf(report.Subject.Id),
        };

        /// <summary>What tells the Report apart in an element id.</summary>
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{report.Subject.Kind.ToString().ToLowerInvariant()}-{report.Subject.Id}");

        /// <summary>Whether the Report is on a team, a project or a portfolio, and the team that is in.</summary>
        public string DetailIn(IStringLocalizer<Strings> localizer) =>
            report.TeamName is { } team ? localizer[$"Report{report.Subject.Kind}In", team.Isolated()] : localizer["ReportTeam"];
    }
}

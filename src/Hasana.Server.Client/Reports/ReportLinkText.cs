using System.Globalization;
using Hasana.Application.Reports;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Reports;

/// <summary>Where a listed Report opens and the words that tell what it is on.</summary>
internal static class ReportLinkText
{
    extension(ReportLink report)
    {
        /// <summary>The address of the Report.</summary>
        public string Path => report.Subject.ReportPath;

        /// <summary>The address of the Report on the period its <see cref="ReportGlance" /> covers.</summary>
        public string GlancePath => ReportAddress.On(report.Path, ReportPeriod.FourWeeks);

        /// <summary>What tells the Report apart in an element id.</summary>
        public string Key => string.Create(CultureInfo.InvariantCulture, $"{report.Subject.Kind.ToString().ToLowerInvariant()}-{report.Subject.Id}");

        /// <summary>Whether the Report is on a team, a project or a portfolio, and the team that is in.</summary>
        public string DetailIn(IStringLocalizer<Strings> localizer) =>
            report.TeamName is { } team ? localizer[$"Report{report.Subject.Kind}In", team.Isolated()] : localizer["ReportTeam"];
    }
}

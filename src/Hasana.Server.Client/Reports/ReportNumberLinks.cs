using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Domain.Reports;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>The addresses between a Report's numbers and the lists of what they count.</summary>
internal static class ReportNumberLinks
{
    extension(ReportSubject subject)
    {
        /// <summary>The address of its Report.</summary>
        public string ReportPath => subject.Kind switch
        {
            ReportSubjectKind.Team => TeamReportPage.PathOf(subject.Id),
            ReportSubjectKind.Project => Application.Projects.ProjectLink.ReportPathOf(subject.Id),
            _ => PortfolioReportPage.PathOf(subject.Id),
        };
    }

    extension(ReportCondition condition)
    {
        /// <summary>The address of the tasks <paramref name="number" /> counts; null when <paramref name="figures" /> count none in it.</summary>
        public string? HrefOf(ReportNumber number, CycleFigures figures) => figures.Counts(number) ? condition.ListPath(number) : null;

        /// <summary>The address of the reviews <paramref name="number" /> counts; null when <paramref name="figures" /> count none in it that may be listed.</summary>
        public string? HrefOf(ReportNumber number, ReviewFigures figures) => figures.Lists(number) ? condition.ListPath(number) : null;

        /// <summary>The address of the Report it is a number of, over the days and grouped the way it was read.</summary>
        public string ReportPath(NavigationManager navigation)
        {
            ReportDates? dates = condition.Within ?? condition.Dates;
            Dictionary<string, object?> query = ReportAddress.Write(ReportPeriod.OwnDates, new Components.DateRange(dates?.From, dates?.To));
            query[ReportAddress.GROUP_QUERY] = condition.By is { } by ? ReportAddress.WriteGrouping(by) : null;
            return navigation.GetUriWithQueryParameters(condition.Subject?.ReportPath ?? MyReportPage.ROUTE, query);
        }

        private string ListPath(ReportNumber number) => SearchAddress.Write(new SearchQuery(string.Empty, Report: condition with { Number = number }));
    }
}

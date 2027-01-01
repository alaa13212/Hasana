using Hasana.Application.Portfolios;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What the page of a portfolio says of its filter.</summary>
public static class PortfolioFilterText
{
    /// <summary>That the filter of <paramref name="shape" /> lets nothing of <paramref name="detail" /> through, or only completed projects that are hidden; null without a filter and while a row shows.</summary>
    public static string? NoMatchIn(this IStringLocalizer<Strings> localizer, PortfolioDetail detail, PortfolioTableShape shape) =>
        shape.Filter is not { IsAsking: true } || shape.CountOf(detail).Shown > 0 || shape.PortfoliosOf(detail).Count > 0 ? null
        : localizer[shape.HiddenCountOf(detail) > 0 ? "OnlyCompletedProjectsMatch" : "NoPortfolioProjectMatches"].Value;

    /// <summary>How many projects of <paramref name="detail" /> show as <paramref name="shape" /> has it, and of how many under a filter.</summary>
    public static string CountIn(this IStringLocalizer<Strings> localizer, PortfolioDetail detail, PortfolioTableShape shape)
    {
        (int shown, int total) = shape.CountOf(detail);
        return shape.Filter is { IsAsking: true } ? localizer["ProjectsShownOf".PluralKey(total), shown, total] : localizer["ProjectsShown".PluralKey(shown), shown];
    }
}

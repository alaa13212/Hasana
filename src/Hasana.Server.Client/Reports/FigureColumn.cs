using Hasana.Application.Reports;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>A column of a table of a Report's figures: its heading, the number its cells open and their words.</summary>
public sealed record FigureColumn<TFigures>(string Title, ReportNumber Number, Func<TFigures, string> TextOf)
{
    /// <summary>The figures of a row that tell whether <see cref="Number" /> opens a list.</summary>
    public required Func<TFigures, IReportFigures> CountedIn { get; init; }

    /// <summary>Whether a cell tells of something late.</summary>
    public Func<TFigures, bool> IsLate { get; init; } = _ => false;

    /// <summary>What draws the figure, under its words; null for nothing.</summary>
    public RenderFragment<TFigures>? Drawing { get; init; }
}

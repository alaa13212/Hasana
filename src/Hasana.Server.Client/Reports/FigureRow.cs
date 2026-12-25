using Hasana.Application.Reports;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Reports;

/// <summary>A row of a table of a Report's figures.</summary>
public sealed class FigureRow<TFigures>
{
    /// <summary>What tells the row from the others.</summary>
    public required object Key { get; init; }

    /// <summary>What the row is of, as plain text for screen readers.</summary>
    public required string Name { get; init; }

    /// <summary>The row's name as it is shown.</summary>
    public required RenderFragment Heading { get; init; }

    /// <summary>What its cells tell.</summary>
    public required TFigures Figures { get; init; }

    /// <summary>What every number in it shares.</summary>
    public required ReportCondition Counted { get; init; }
}

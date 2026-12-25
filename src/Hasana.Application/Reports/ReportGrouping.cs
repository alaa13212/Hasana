namespace Hasana.Application.Reports;

/// <summary>What the table of a Report has a row for each of.</summary>
public enum ReportGrouping
{
    /// <summary>The teams that had the task, each with its own part of it.</summary>
    Team,

    /// <summary>The projects that list the task.</summary>
    Project,

    /// <summary>The Review types and Deliverable kinds asked on the task.</summary>
    ReviewType,

    Tag,

    /// <summary>The values of a dropdown Custom field, matched by its name across projects.</summary>
    Field,
}

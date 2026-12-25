namespace Hasana.Application.Reports;

/// <summary>What a row of a grouped Report stands for, in the order the rows stand in.</summary>
public enum ReportRowKind
{
    /// <summary>One team, project, Review type, Tag or field value.</summary>
    Named,

    /// <summary>The tasks and reviews that have none.</summary>
    None,

    /// <summary>Those whose project, Tags or values the reader may not read.</summary>
    Private,
}

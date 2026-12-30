namespace Hasana.Server.Client.Calendar;

/// <summary>Whether a picker takes a Start date beside its date.</summary>
internal enum StartDateRoom
{
    /// <summary>It never does.</summary>
    None,

    /// <summary>It would if the task had an assignee.</summary>
    NeedsAssignee,

    /// <summary>It does.</summary>
    Open,
}

namespace Hasana.Application.Reports;

/// <summary>A number of a Report that opens the tasks or reviews counted in it.</summary>
public enum ReportNumber
{
    /// <summary>The completed tasks, by their Cycle time.</summary>
    Completed,

    /// <summary>The slowest tenth of the completed tasks, by their Cycle time.</summary>
    SlowestTenth,

    /// <summary>The completed tasks that waited for reviews, by their Review wait.</summary>
    ReviewWait,

    /// <summary>The tasks that waited in an Intake, by their Intake wait.</summary>
    IntakeWait,

    /// <summary>The reviews and decisions asked.</summary>
    Asked,

    /// <summary>The Late reviews.</summary>
    Late,

    /// <summary>The reviews and decisions answered.</summary>
    Answered,

    /// <summary>The reviews and decisions still waiting for an answer.</summary>
    Waiting,
}

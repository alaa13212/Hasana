namespace Hasana.Domain.Portfolios;

/// <summary>A column a portfolio's table may show beside each item's name and summary, in the order the table shows them; its Portfolio fields come after.</summary>
public enum PortfolioColumn
{
    /// <summary>The team that owns the item.</summary>
    OwningTeam,

    /// <summary>The person named Project owner.</summary>
    ProjectOwner,

    /// <summary>How many of a Delivery project's Milestones are reached.</summary>
    MilestoneProgress,

    /// <summary>How many of the project's open tasks are late.</summary>
    LateTasks,

    /// <summary>When a Delivery project's latest Status update was posted.</summary>
    LastStatusUpdate,

    /// <summary>A Delivery project's start date.</summary>
    StartDate,

    /// <summary>A Delivery project's next open Milestone.</summary>
    NextMilestone,

    /// <summary>How many of the project's open tasks wait in a team's Intake.</summary>
    WaitingInIntake,

    /// <summary>The goals the item is connected to.</summary>
    Goals,
}

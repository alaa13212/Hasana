namespace Hasana.Server.Client.Components;

/// <summary>A ready Rule offered while a project has none.</summary>
public enum RuleExample
{
    /// <summary>A task moved to the last section is set to done.</summary>
    FinishedWork,

    /// <summary>A task still to do is set to in progress on its Start date.</summary>
    StartDate,

    /// <summary>A task added to the project moves to the first section.</summary>
    NewWork,
}

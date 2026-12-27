namespace Hasana.Server.Client.Shortcuts;

/// <summary>What an action on a task is about, in the order the menu of a row lists them.</summary>
public enum ActGroup
{
    /// <summary>Its status, assignee and dates, and what waits for the person's answer.</summary>
    Work,

    /// <summary>Its Intake.</summary>
    Triage,

    /// <summary>What it holds and where it is listed.</summary>
    Contents,

    /// <summary>Who follows it, and what others are asked or told about it.</summary>
    Others,

    /// <summary>Its address and copies of it.</summary>
    Copies,

    Removal,
}

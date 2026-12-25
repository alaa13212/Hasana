namespace Hasana.Server.Client.Selecting;

/// <summary>What a dialog asks for before it changes a Selection.</summary>
public enum SelectionFormKind
{
    StartDate,
    RequestedDate,
    Project,
    Forward,
    Decline,
    ReturnToIntake,
    HandOff,
}

namespace Hasana.Application.Selections;

/// <summary>What a person does to every task of a Selection at once, apart from its tags and its place in projects.</summary>
public enum SelectionAction
{
    MarkComplete,

    SetToDo,

    SetInProgress,

    Follow,

    StopFollowing,

    Delete,

    Assign,

    ChangeDates,

    SetRequestedDate,

    SetField,

    AddToProject,

    Forward,

    Claim,

    Decline,

    ReturnToIntake,

    HandOff,
}

namespace Hasana.Application.Intake;

/// <summary>What is read beside a task to list it in an Intake: whether it is past the triage target, and the note its assignee returned it with, if they did.</summary>
public readonly record struct IntakeRowReadout(bool IsPastTriageTarget, string? ReturnNote);

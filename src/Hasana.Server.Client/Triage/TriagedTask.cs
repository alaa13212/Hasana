namespace Hasana.Server.Client.Triage;

/// <summary>An Intake item being triaged, by its id and its name.</summary>
public readonly record struct TriagedTask(long Id, string Name);

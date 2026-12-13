namespace Hasana.Application.Intake;

/// <summary>A task an Intake item can be merged into as its duplicate.</summary>
public sealed record OriginalChoice(long Id, string Name);

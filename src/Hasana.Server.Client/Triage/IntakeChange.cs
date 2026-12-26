using Hasana.Application.Intake;

namespace Hasana.Server.Client.Triage;

/// <summary>A change of the Intakes on a page: how they show it at once, and what sends it.</summary>
public readonly record struct IntakeChange(Func<IReadOnlyList<IntakeGroup>, IReadOnlyList<IntakeGroup>> Make, Func<Task> Send);

namespace Hasana.Application.Tasks;

/// <summary>What the caller may do with a task waiting in an Intake; neither for any other task.</summary>
/// <param name="CanTriage">Whether they lead or dispatch the Intake's team or a team above.</param>
/// <param name="CanClaim">Whether they are a member of the Intake's team and it allows claiming.</param>
public readonly record struct TriageRights(bool CanTriage, bool CanClaim);

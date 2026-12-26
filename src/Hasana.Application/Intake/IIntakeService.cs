using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.RemoteService;

namespace Hasana.Application.Intake;

[RemoteService]
public interface IIntakeService
{
    /// <summary>
    ///     The open tasks waiting with no person in a team's Intake and in that of every team below it, the team itself
    ///     first, oldest task first unless the query sorts them, each with its tasks to reassign apart, leaving out tasks the caller may not
    ///     read or the query's filter turns away; refuses with <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(IntakeQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Asks the Requester of an Intake item a question, kept as a comment on the task; for those who triage it, others refused with <see cref="Refusal.TriageNotAllowed" />.
    ///     Also refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.NotInIntake" />, <see cref="Refusal.NoRequester" />, <see cref="Refusal.MissingQuestion" /> or <see cref="Refusal.CommentTooLong" />.
    /// </summary>
    Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Declines an Intake item with a reason, leaving it Rejected, tells its Requester and answers the token that undoes it, but none when declining makes its next copy; refuses as
    ///     <see cref="AskRequesterAsync" /> does, or with <see cref="Refusal.MissingDeclineReason" /> or <see cref="Refusal.DeclineReasonTooLong" />.
    /// </summary>
    Task<StatusChangeResult> DeclineAsync(DeclineForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The tasks an Intake item is likely to repeat, newest first: the open ones of its project, of its team's projects
    ///     and assigned to its team, that the caller may read; none when the caller may not triage it.
    /// </summary>
    Task<IReadOnlyList<OriginalChoice>> GetOriginalsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>
    ///     Merges an Intake item into the task it repeats, leaving it Rejected, and tells its Requester; refuses as
    ///     <see cref="AskRequesterAsync" /> does, or with <see cref="Refusal.MergeIntoItself" /> or <see cref="Refusal.MergeIntoRejected" />.
    /// </summary>
    Task MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Moves an Intake item to another team's Intake, keeping its Suggested assignee and its Requester, whom the caller becomes when it has none; refuses as
    ///     <see cref="AskRequesterAsync" /> does, or with <see cref="Refusal.UnknownTeam" />, <see cref="Refusal.TeamRetired" /> or <see cref="Refusal.AlreadyInThatIntake" />.
    /// </summary>
    Task ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Assigns an Intake item to the caller, a member of its team, when that team allows claiming; refuses with
    ///     <see cref="Refusal.UnknownTask" />, <see cref="Refusal.NotInIntake" /> or <see cref="Refusal.ClaimNotAllowed" />.
    /// </summary>
    Task ClaimAsync(long taskId, CancellationToken cancellationToken);
}

using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Forms;

/// <summary>Fills in a team's Offered forms on a task the team is assigned.</summary>
[RemoteService]
public interface ITaskFormService
{
    /// <summary>
    ///     The Offered forms that take answers of the team whose Intake the assignment lands in, by name, each marked required when the
    ///     team takes the task from the caller only through one; none when it lands in no Intake. Refuses as assigning does, except for want of a Form.
    /// </summary>
    [SecretAnswer]
    Task<IReadOnlyList<OfferedForm>> GetAssignmentFormsAsync(AssignmentFormsQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     The Form as it is filled in on a task the caller may read, without the question for the name. Refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.UnknownForm" />, <see cref="Refusal.FormClosed" />, and with <see cref="Refusal.FormNotOffered" /> one its team does not offer.
    /// </summary>
    [SecretAnswer]
    Task<OpenFormView> GetFormAsync(TaskFormQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Puts the answers on the task, lists it in the Form's project and assigns it to the Intake of the Form's team, all or nothing. Refuses as <see cref="GetFormAsync" />,
    ///     <see cref="IFormService.SendAsync" /> and assigning do, with <see cref="Refusal.RequestedDateNotAllowed" /> a date that a Requester other than the sender
    ///     settles, with <see cref="Refusal.AgentHandOffNotAllowed" /> an agent's sending on a task that is with another team, with <see cref="Refusal.MoreReadersNotConfirmed" /> until the sender confirms that more people can read the task or its subtasks, and with <see cref="Refusal.MilestoneNotForIntake" /> a Milestone.
    /// </summary>
    Task<SentForm> SendAsync(TaskFormSubmission submission, CancellationToken cancellationToken);
}

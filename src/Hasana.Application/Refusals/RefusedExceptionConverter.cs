using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Selections;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.RemoteService;

namespace Hasana.Application.Refusals;

/// <summary>
///     Carries a <see cref="RefusedException" /> across the HTTP API as its <see cref="Refusal" /> code, and each kind of it that says more as what it says: the refused answers or assignees, the tasks
///     in the way, the forms to fill in, what the team still has, the person to confirm, who loses what or the people it names. A <see cref="RemoteCallTooLargeException" /> goes as <see cref="Refusal.TooMuchSent" />.
/// </summary>
internal sealed class RefusedExceptionConverter : IRemoteExceptionConverter
{
    private const string TYPE = "refused";
    private const string ANSWERS_TYPE = "answers-refused";
    private const string TEMPLATE_ASSIGNEES_TYPE = "template-assignees-refused";
    private const string SELECTION_TYPE = "selection-refused";
    private const string FORM_REQUIRED_TYPE = "form-required";
    private const string TEAM_REMOVAL_TYPE = "team-removal-refused";
    private const string UNCONFIRMED_INVITE_TYPE = "unconfirmed-invite";
    private const string UNCONFIRMED_STANDING_LOSS_TYPE = "unconfirmed-standing-loss";
    private const string PEOPLE_TYPE = "people-refused";

    public bool TryToError(Exception exception, [NotNullWhen(true)] out RemoteError? error)
    {
        error = exception switch
        {
            AnswersRefusedException answers => new RemoteError(ANSWERS_TYPE, RemoteJson.ToElement(answers.Answers)),
            TemplateAssigneesRefusedException assignees => new RemoteError(TEMPLATE_ASSIGNEES_TYPE, RemoteJson.ToElement(assignees.Refusal)),
            SelectionRefusedException selection => new RemoteError(SELECTION_TYPE, RemoteJson.ToElement(selection.Tasks)),
            FormRequiredException required => new RemoteError(FORM_REQUIRED_TYPE, RemoteJson.ToElement(required.Forms)),
            TeamRemovalRefusedException removal => new RemoteError(TEAM_REMOVAL_TYPE, RemoteJson.ToElement(removal.Refusal)),
            UnconfirmedInviteException unconfirmed => new RemoteError(UNCONFIRMED_INVITE_TYPE, RemoteJson.ToElement(unconfirmed.Holder)),
            UnconfirmedStandingLossException unconfirmed => new RemoteError(UNCONFIRMED_STANDING_LOSS_TYPE, RemoteJson.ToElement(unconfirmed.Losses)),
            PeopleRefusedException people => new RemoteError(PEOPLE_TYPE, RemoteJson.ToElement(people.Refusal)),
            RemoteCallTooLargeException => new RemoteError(TYPE, RemoteJson.ToElement(Refusal.TooMuchSent)),
            RefusedException refused => new RemoteError(TYPE, RemoteJson.ToElement(refused.Reason)),
            _ => null,
        };
        return error is not null;
    }

    public bool TryToException(RemoteError error, [NotNullWhen(true)] out Exception? exception)
    {
        exception = error.Type switch
        {
            TYPE => new RefusedException(error.Data.Deserialize<Refusal>(RemoteJson.OPTIONS)),
            ANSWERS_TYPE => new AnswersRefusedException(error.Data.Deserialize<IReadOnlyList<AnswerRefusal>>(RemoteJson.OPTIONS)!),
            TEMPLATE_ASSIGNEES_TYPE => new TemplateAssigneesRefusedException(error.Data.Deserialize<TemplateAssigneesRefusal>(RemoteJson.OPTIONS)!),
            SELECTION_TYPE => new SelectionRefusedException(error.Data.Deserialize<IReadOnlyList<BlockingTask>>(RemoteJson.OPTIONS)!),
            FORM_REQUIRED_TYPE => new FormRequiredException(error.Data.Deserialize<IReadOnlyList<OfferedForm>>(RemoteJson.OPTIONS)!),
            TEAM_REMOVAL_TYPE => new TeamRemovalRefusedException(error.Data.Deserialize<TeamRemovalRefusal>(RemoteJson.OPTIONS)!),
            UNCONFIRMED_INVITE_TYPE => new UnconfirmedInviteException(error.Data.Deserialize<PersonSummary>(RemoteJson.OPTIONS)!),
            UNCONFIRMED_STANDING_LOSS_TYPE => new UnconfirmedStandingLossException(error.Data.Deserialize<IReadOnlyList<StandingLoss>>(RemoteJson.OPTIONS)!),
            PEOPLE_TYPE => new PeopleRefusedException(error.Data.Deserialize<PeopleRefusal>(RemoteJson.OPTIONS)!),
            _ => null,
        };
        return exception is not null;
    }
}

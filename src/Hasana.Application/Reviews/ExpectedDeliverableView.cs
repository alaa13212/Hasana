using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Reviews;

/// <summary>An Expected deliverable as its task shows it, with the person or team that is to approve it, both null for nobody.</summary>
/// <param name="Name">Empty when it goes by the name of its kind.</param>
public sealed record ExpectedDeliverableView(long Id, string Name, string Note, DeliverableKindSummary? Kind, PersonSummary? Approver, TeamSummary? ApproverTeam)
{
    /// <summary>One not added yet, that holds nothing.</summary>
    public static ExpectedDeliverableView NEW { get; } = new(0, string.Empty, string.Empty, null, null, null);

    /// <summary>The view of <paramref name="expected" />, whose kind and approver are loaded.</summary>
    public static ExpectedDeliverableView From(ExpectedDeliverable expected) => new(expected.Id, expected.Name, expected.Note,
        expected.Kind is null ? null : DeliverableKindSummary.From(expected.Kind),
        expected.Approver is null ? null : PersonSummary.From(expected.Approver),
        expected.ApproverTeam is null ? null : TeamSummary.From(expected.ApproverTeam));

    /// <summary>The view as <paramref name="form" />, answered from <paramref name="options" />, makes it before the server answers.</summary>
    public ExpectedDeliverableView Changed(ExpectedDeliverableForm form, ExpectedDeliverableOptions options) => this with
    {
        Name = form.Name.Trim(),
        Note = form.Note.Trim(),
        Kind = form.KindId == Kind?.Id ? Kind : options.Kinds.Where(kind => kind.Id == form.KindId).Select(DeliverableKindSummary.From).FirstOrDefault(),
        Approver = form.ApproverId == Approver?.Id ? Approver : options.Approvers.FirstOrDefault(person => person.Id == form.ApproverId),
        ApproverTeam = form.ApproverTeamId == ApproverTeam?.Id ? ApproverTeam : options.Teams.FirstOrDefault(team => team.Id == form.ApproverTeamId),
    };
}

using System.ComponentModel;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Agents;

/// <summary>What an agent sets on one Expected deliverable, a new one unless it names an id; what is left out stays, or is empty on a new one.</summary>
public sealed record AgentExpectedEdit(
    [property: Description("The id of the expected deliverable to change, as get_task gives it; none to add one.")]
    long? Id = null,
    [property: Description("Its name. Needed without a kind; with one and an empty name, it goes by the name of the kind.")]
    string? Name = null,
    [property: Description("The id of its kind, from get_expected_options; 0 for none.")]
    long? KindId = null,
    [property: Description("A note, such as sizes and formats, as plain text; empty to clear it.")]
    string? Note = null,
    [property: Description("Who approves it; without a person or team, nobody does.")]
    AgentApproverChoice? Approver = null)
{
    /// <summary>The kind id that stands for no kind.</summary>
    private const long NO_KIND = 0;

    /// <summary>Sets on <paramref name="form" /> what is not left out.</summary>
    public void Fill(ExpectedDeliverableForm form)
    {
        form.Name = Name ?? form.Name;
        form.Note = Note ?? form.Note;
        if (KindId is { } kindId)
            form.KindId = kindId == NO_KIND ? null : kindId;

        if (Approver is not null)
            form.Approver = Approver.ToApprover();
    }
}

/// <summary>The person or the team an agent names to approve an Expected deliverable; neither for nobody.</summary>
public sealed record AgentApproverChoice(
    [property: Description("The person who approves it.")]
    long? PersonId = null,
    [property: Description("The team that approves it, instead of a person.")]
    long? TeamId = null)
{
    /// <summary>The approver it names, null for nobody; refuses with <see cref="Refusal.ReviewReviewerNotAllowed" /> both a person and a team.</summary>
    public ExpectedApprover? ToApprover() => (PersonId, TeamId) switch
    {
        ({ } personId, null) => ExpectedApprover.Person(personId),
        (null, { } teamId) => ExpectedApprover.Team(teamId),
        (null, null) => null,
        _ => throw new RefusedException(Refusal.ReviewReviewerNotAllowed),
    };
}

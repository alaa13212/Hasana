using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who approves what is expected on the tasks of a project template's Task templates, and in the projects made from it.</summary>
public sealed class ExpectedInProjectTemplateTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task A_role_that_approves_is_whoever_fills_it_and_somebody_still_to_be_named_when_skipped()
    {
        await AddListAsync();

        Assert.Equal([ExpectedApprover.Person(Cast.Omar.Id), ExpectedApprover.Team(AirId), ExpectedApprover.ASKER], await ApproversInAsync(await UseAsync(With(DesignerId, Cast.Omar), new TemplateRoleFill(CrewId, TeamId: AirId))));
        Assert.Equal([ExpectedApprover.SOMEBODY, ExpectedApprover.SOMEBODY, ExpectedApprover.ASKER], await ApproversInAsync(await UseAsync()));
    }

    [Fact]
    public async Task The_roles_are_on_offer_in_their_order_and_one_of_another_template_is_refused()
    {
        long id = await AddListAsync();

        ExpectedDeliverableOptions options = await TaskTemplates(Cast.Mona).GetExpectedOptionsAsync(id, Ct);

        Assert.True(options.CanNameAsker);
        Assert.Equal(["Designer", "Crew"], options.Roles.Select(role => role.Name));
        Assert.Equal(["Designer", "Crew", ""], (await ItemsAsync(id)).Select(item => item.Approver?.Name));
        TaskTemplateForm form = TaskTemplateForm.From(await TaskTemplates(Cast.Mona).GetTemplateAsync(id, Ct));
        form.Tasks[0].Expected[0].Approver = ExpectedApprover.Role(TestWorkspace.UNKNOWN_ID);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTemplateRole, () => TaskTemplates(Cast.Mona).ChangeTemplateAsync(form, Ct));
    }

    [Fact]
    public async Task A_removed_role_leaves_what_it_was_to_approve_to_somebody()
    {
        long id = await AddListAsync();
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        form.Roles = [new TemplateRoleAnswer(CrewId, "Crew")];

        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        Assert.Equal([ExpectedApprover.SOMEBODY, ExpectedApprover.Role(CrewId), ExpectedApprover.ASKER], (await ItemsAsync(id)).Select(item => item.Approver?.Who));
    }

    [Fact]
    public async Task A_project_saved_as_a_template_keeps_the_lists_of_its_Task_templates()
    {
        await AddListAsync();
        long projectId = (await UseAsync(With(DesignerId, Cast.Omar))).ProjectId;

        long kept = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = projectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);

        long id = Assert.Single((await Parts(Cast.Mona).GetPartsAsync(kept, Ct)).TaskTemplates).Id;
        Assert.Equal(["Hero", "Poster", "Sign-off"], (await ItemsAsync(id)).Select(item => item.Name));
    }

    /// <summary>Adds a Task template that expects one thing from the Designer's approval, one from the Crew's and one from whoever asks; answers its id.</summary>
    private async Task<long> AddListAsync()
    {
        await AddTaskTemplateAsync("Launch", form => form.Tasks[0].Expected =
        [
            new TemplateExpectedForm { Name = "Hero", Approver = ExpectedApprover.Role(DesignerId) },
            new TemplateExpectedForm { Name = "Poster", Approver = ExpectedApprover.Role(CrewId) },
            new TemplateExpectedForm { Name = "Sign-off", Approver = ExpectedApprover.ASKER },
        ]);
        return Assert.Single((await Parts(Cast.Mona).GetPartsAsync(Template.Id, Ct)).TaskTemplates).Id;
    }

    private async Task<IReadOnlyList<ExpectedDeliverableView>> ItemsAsync(long id) => (await TaskTemplates(Cast.Mona).GetTemplateAsync(id, Ct)).Tasks[0].Expected;

    private async Task<IEnumerable<ExpectedApprover?>> ApproversInAsync(ProjectFromTemplate made)
    {
        long id = Assert.Single((await TaskTemplates(Cast.Mona).GetTemplatesAsync(made.ProjectId, Ct)).Templates).Id;
        return (await ItemsAsync(id)).Select(item => item.Approver?.Who);
    }
}

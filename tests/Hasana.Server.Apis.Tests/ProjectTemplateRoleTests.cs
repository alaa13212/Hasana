using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The roles and review rules of project templates.</summary>
public sealed class ProjectTemplateRoleTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task A_person_who_fills_a_role_becomes_that_Project_role_and_a_team_does_not()
    {
        ProjectFromTemplate made = await UseAsync(With(DesignerId, Cast.Omar), new TemplateRoleFill(CrewId, TeamId: AirId));

        Assert.Equal([("Omar Haddad", "Designer")], await RolesOfAsync(made.ProjectId));
        Assert.True(made.IsWhole);
        Assert.Equal(["Designer", "Crew"], (await Templates(Cast.Omar).GetTemplatesAsync(Ct)).Single().Roles.Select(role => role.Name));
    }

    [Fact]
    public async Task A_skipped_role_names_nobody_and_one_person_can_fill_several()
    {
        Assert.Empty(await RolesOfAsync((await UseAsync()).ProjectId));
        Assert.Empty(await RolesOfAsync((await UseAsync(new TemplateRoleFill(CrewId))).ProjectId));

        Assert.Equal([("Omar Haddad", "Designer / Crew")], await RolesOfAsync((await UseAsync(With(DesignerId, Cast.Omar), With(CrewId, Cast.Omar))).ProjectId));
    }

    [Fact]
    public async Task Who_may_not_read_the_new_Private_project_is_left_out_as_its_Project_role_and_named()
    {
        ProjectTemplateForm form = await TemplateFormAsync();
        form.ProjectVisibility = ItemVisibility.Private;
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        ProjectFromTemplate made = await UseAsync(With(DesignerId, Cast.Omar), With(CrewId, Cast.Dina));

        Assert.Equal(["Omar Haddad"], made.LeftOutRolePeople);
        Assert.False(made.IsWhole);
        Assert.Equal([("Dina Saleh", "Crew")], await RolesOfAsync(made.ProjectId));
    }

    [Fact]
    public async Task What_fills_no_role_is_refused_and_makes_nothing()
    {
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        (Refusal Expected, TemplateRoleFill[] Fills)[] cases =
        [
            (Refusal.UnknownTemplateRole, [With(0, Cast.Omar)]),
            (Refusal.InvalidTemplateRoleFill, [With(DesignerId, Cast.Omar), With(DesignerId, Cast.Dina)]),
            (Refusal.InvalidTemplateRoleFill, [new TemplateRoleFill(DesignerId, Cast.Omar.Id, AirId)]),
            (Refusal.InvalidTemplateRoleFill, [With(DesignerId, Huda)]),
            (Refusal.InvalidTemplateRoleFill, [new TemplateRoleFill(DesignerId, TeamId: 0)]),
        ];
        foreach ((Refusal expected, TemplateRoleFill[] fills) in cases)
            await TestWorkspace.AssertRefusedAsync(expected, () => UseAsync(fills));

        Assert.DoesNotContain(await Cast.Mona.Projects.GetProjectsAsync(Ct), project => project.Name == "Autumn");
    }

    [Fact]
    public async Task Roles_need_names_of_their_own_and_keep_who_names_them_when_renamed()
    {
        foreach ((Refusal expected, string name) in new[] { (Refusal.MissingTemplateRole, " "), (Refusal.DuplicateTemplateRole, "designer ") })
        {
            ProjectTemplateForm wrong = await TemplateFormAsync();
            wrong.Roles = [.. wrong.Roles, new TemplateRoleAnswer(null, name)];
            await TestWorkspace.AssertRefusedAsync(expected, () => Templates(Cast.Mona).ChangeTemplateAsync(wrong, Ct));
        }

        ProjectTemplateForm form = await TemplateFormAsync();
        form.Roles = [new TemplateRoleAnswer(CrewId, "Builders"), new TemplateRoleAnswer(DesignerId, "Designer")];
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        Assert.Equal([new TemplateRoleAnswer(CrewId, "Builders"), new TemplateRoleAnswer(DesignerId, "Designer")], (await TemplateFormAsync()).Roles);
    }

    [Fact]
    public async Task A_role_is_named_no_longer_than_a_Project_role()
    {
        ProjectTemplateForm form = await TemplateFormAsync();
        form.Roles = [.. form.Roles, new TemplateRoleAnswer(null, new string('a', ProjectRole.MAX_LABEL_LENGTH + 1))];
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectRoleTooLong, () => Templates(Cast.Mona).ChangeTemplateAsync(form, Ct));

        form.Roles = [new TemplateRoleAnswer(null, new string('a', ProjectRole.MAX_LABEL_LENGTH))];
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);

        Assert.Equal(ProjectRole.MAX_LABEL_LENGTH, Assert.Single((await TemplateFormAsync()).Roles).Name.Length);
    }

    [Fact]
    public async Task A_project_saved_as_a_template_keeps_the_labels_of_its_Project_roles_once_each()
    {
        foreach ((TestWorkspace.Member person, string label) in new[] { (Cast.Dina, "Reviewer"), (Cast.Omar, "Writer"), (Cast.Sami, "reviewer") })
            await Cast.Workspace.Server.Api<IProjectRoleService>(Cast.Mona.Browser).SetRoleAsync(new ProjectRoleForm { ProjectId = Cast.ProjectId, PersonId = person.Id, Label = label }, Ct);

        long id = await SaveAsTemplateAsync(Cast.Mona, Cast.ArtId);

        Assert.Equal(["reviewer", "Writer"], (await Templates(Cast.Mona).GetTemplateAsync(id, Ct)).Roles.Select(role => role.Name), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Only_the_team_lead_or_a_lead_above_sets_the_review_rules_of_a_template()
    {
        TemplateReviewRulesForm form = StrictRules();
        foreach (TestWorkspace.Member member in new[] { Cast.Mona, Cast.Dina, Cast.Omar })
            await TestWorkspace.AssertRefusedAsync(member == Cast.Omar ? Refusal.ProjectTemplateChangeNotAllowed : Refusal.ReviewRulesNotAllowed, () => Templates(member).SetReviewRulesAsync(form, Ct));

        await Templates(Cast.Lina).SetReviewRulesAsync(form, Ct);

        ProjectReviewRules seen = await Templates(Cast.Mona).GetReviewRulesAsync(Template.Id, Ct);
        Assert.Equal((false, true, true, false), (seen.ShouldCompleteOnApproval, seen.ShouldCountStaleApprovals, seen.ShouldRequireMerge, seen.CanEdit));
        Assert.Equal(["Dina Saleh"], seen.RequiredReviewers.Select(person => person.Name));
        Assert.True((await Templates(Cast.Sami).GetReviewRulesAsync(Template.Id, Ct)).CanEdit);
    }

    [Fact]
    public async Task Review_rules_come_along_to_the_template_team_and_below_or_where_the_caller_may_set_them()
    {
        await Templates(Cast.Sami).SetReviewRulesAsync(StrictRules(), Ct);

        ProjectFromTemplate atHome = await UseAsync();
        ProjectFromTemplateForm elsewhere = FormFor(Huda);
        elsewhere.TeamId = AirId;
        ProjectFromTemplate asLead = await UseAsync(Huda, elsewhere);
        TestWorkspace.Member member = await Cast.Workspace.AddPersonToAsync("Rami Saleh", (AirId, TeamRole.Member));
        ProjectFromTemplate asMember = await UseAsync(member, elsewhere);

        Assert.Equal((false, false, true), (atHome.HasUsualReviewRules, asLead.HasUsualReviewRules, asMember.HasUsualReviewRules));
        Assert.Equal((false, 1), await RulesInAsync(atHome.ProjectId));
        Assert.Equal((false, 1), await RulesInAsync(asLead.ProjectId));
        Assert.Equal((true, 0), await RulesInAsync(asMember.ProjectId));
    }

    [Fact]
    public async Task A_required_reviewer_who_is_deactivated_is_left_out_and_named_where_the_review_rules_come_along()
    {
        TemplateReviewRulesForm rules = StrictRules();
        rules.Rules.RequiredReviewerIds = [Cast.Dina.Id, Huda.Id];
        await Templates(Cast.Sami).SetReviewRulesAsync(rules, Ct);
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Huda.Id, Ct);
        TestWorkspace.Member member = await Cast.Workspace.AddPersonToAsync("Rami Saleh", (AirId, TeamRole.Member));
        ProjectFromTemplateForm elsewhere = FormFor(member);
        elsewhere.TeamId = AirId;

        ProjectFromTemplate made = await UseAsync();
        ProjectFromTemplate withUsual = await UseAsync(member, elsewhere);

        Assert.Equal((false, false), (made.IsWhole, made.HasUsualReviewRules));
        Assert.Equal(["Huda Karim"], made.LeftOutReviewers);
        Assert.Equal((false, 1), await RulesInAsync(made.ProjectId));
        Assert.True(withUsual.HasUsualReviewRules);
        Assert.Empty(withUsual.LeftOutReviewers);
    }

    [Fact]
    public async Task Saving_a_project_keeps_its_review_rules_only_for_its_team_and_below_or_where_the_caller_may_set_them()
    {
        await Cast.Sami.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = Cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        TestWorkspace.Member both = await Cast.Workspace.AddPersonToAsync("Nour Aziz", (Cast.StudioId, TeamRole.Member));

        long atHome = await SaveAsTemplateAsync(Cast.Mona, Cast.ArtId);
        long above = await SaveAsTemplateAsync(both, Cast.StudioId);
        long asLead = await SaveAsTemplateAsync(Cast.Lina, Cast.StudioId);

        Assert.False((await Templates(Cast.Mona).GetReviewRulesAsync(atHome, Ct)).ShouldCompleteOnApproval);
        Assert.True((await Templates(Cast.Mona).GetReviewRulesAsync(above, Ct)).ShouldCompleteOnApproval);
        Assert.False((await Templates(Cast.Mona).GetReviewRulesAsync(asLead, Ct)).ShouldCompleteOnApproval);
    }

    private TemplateReviewRulesForm StrictRules() => new()
    {
        TemplateId = Template.Id,
        Rules = new ReviewRulesForm { ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = true, ShouldRequireMerge = true, RequiredReviewerIds = [Cast.Dina.Id] },
    };

    private Task<long> SaveAsTemplateAsync(TestWorkspace.Member member, long teamId) =>
        Templates(member).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = teamId }, Ct);

    private async Task<ProjectTemplateForm> TemplateFormAsync() => ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));

    private async Task<(bool CompletesOnApproval, int Reviewers)> RulesInAsync(long projectId)
    {
        ProjectReviewRules rules = await Cast.Lina.Projects.GetReviewRulesAsync(projectId, Ct);
        return (rules.ShouldCompleteOnApproval, rules.RequiredReviewers.Count);
    }
}

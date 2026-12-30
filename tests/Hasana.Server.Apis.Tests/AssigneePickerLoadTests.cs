using Hasana.Application.Deletion;
using Hasana.Application.Intake;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class AssigneePickerLoadTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Assignee_loads_match_intake_member_load_across_teams_undated_and_private_tasks_excluding_closed_and_deleted()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        IOrganisationSettingsService settings = workspace.Server.Api<IOrganisationSettingsService>(workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.MemberCapacity = 4;
        await settings.ChangeAsync(form, Ct);

        long backend = await workspace.CreateTeamAsync("Backend");
        long research = await workspace.CreateTeamAsync("Research");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Rami Saleh", (backend, TeamRole.Lead));
        TestWorkspace.Member member = await workspace.AddPersonToAsync("Huda Karim", (backend, TeamRole.Member));
        TestWorkspace.Member otherLead = await workspace.AddPersonToAsync("Nadia Mansour", (research, TeamRole.Lead));
        await workspace.Admin.Teams.SetMemberAsync(new() { TeamId = research, PersonId = member.Id, Role = TeamRole.Member }, Ct);

        long sharedProject = await lead.CreateProjectAsync("Platform", backend);
        long hiddenProject = await otherLead.CreateProjectAsync("Confidential", (research, ItemVisibility.Private));
        await otherLead.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = hiddenProject, PersonId = member.Id }, Ct);

        long datedOpen = await lead.QuickAddAsync(sharedProject, "Dated task");
        await lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = datedOpen, PersonId = member.Id, DueDate = new DateOnly(2026, 12, 10) }, Ct);

        long undatedOpen = await lead.QuickAddAsync(sharedProject, "Undated task");
        await lead.AssignAsync(undatedOpen, member.Id);

        long privateOpen = await otherLead.QuickAddAsync(hiddenProject, "Private task");
        await otherLead.AssignAsync(privateOpen, member.Id);

        long doneTask = await lead.QuickAddAsync(sharedProject, "Done task");
        await lead.AssignAsync(doneTask, member.Id);
        await lead.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = doneTask, Status = WorkStatus.Done }, Ct);

        long deletedTask = await lead.QuickAddAsync(sharedProject, "Deleted task");
        await lead.AssignAsync(deletedTask, member.Id);
        await workspace.Server.Api<IDeletionService>(lead.Browser).DeleteTaskAsync(deletedTask, Ct);

        long viewedTask = await lead.QuickAddAsync(sharedProject, "New work");
        AssigneeLoads loads = await lead.Tasks.GetAssigneeLoadsAsync(viewedTask, Ct);
        IntakeGroup intake = Assert.Single(await workspace.Server.Api<IIntakeService>(lead.Browser).GetIntakeAsync(new IntakeQuery { TeamId = backend }, Ct));

        Assert.Equal(4, loads.MemberCapacity);
        Assert.Equal(intake.MemberCapacity, loads.MemberCapacity);
        Assert.Equal(3, loads.OpenTasks[member.Id]);
        Assert.Equal(intake.Members!.Single(item => item.Member.Id == member.Id).OpenTasks, loads.OpenTasks[member.Id]);
        Assert.Equal(0, loads.OpenTasks[lead.Id]);
        Assert.Equal(intake.Members!.Single(item => item.Member.Id == lead.Id).OpenTasks, loads.OpenTasks[lead.Id]);
        Assert.False(loads.OpenTasks.ContainsKey(otherLead.Id));
    }

    [Fact]
    public async Task Only_people_in_teams_with_SeeWorkload_are_sent_and_portfolio_workloads_do_not_count()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        long parent = await workspace.CreateTeamAsync("Product");
        long subteam = await workspace.CreateTeamAsync("Platform", parent);
        long external = await workspace.CreateTeamAsync("Marketing");

        TestWorkspace.Member member = await workspace.AddPersonToAsync("Huda Karim", (parent, TeamRole.Member));
        TestWorkspace.Member subMember = await workspace.AddPersonToAsync("Tariq Nabil", (subteam, TeamRole.Member));
        TestWorkspace.Member externalMember = await workspace.AddPersonToAsync("Nadia Mansour", (external, TeamRole.Lead));
        TestWorkspace.Member guestInParent = await workspace.AddPersonToAsync("Gus Farouk", (parent, TeamRole.Guest));
        await workspace.Admin.Teams.SetMemberAsync(new() { TeamId = external, PersonId = guestInParent.Id, Role = TeamRole.Member }, Ct);

        long parentProject = await member.CreateProjectAsync("Core", parent);
        long externalProject = await externalMember.CreateProjectAsync("Campaign", external);
        long externalTask = await externalMember.QuickAddAsync(externalProject, "Launch ad");
        await externalMember.AssignAsync(externalTask, externalMember.Id);

        IPortfolioService externalPortfolios = workspace.Server.Api<IPortfolioService>(externalMember.Browser);
        long portfolioId = await externalPortfolios.CreatePortfolioAsync(
            new NewPortfolioForm { TeamId = external, Name = "Public roadmap", Visibility = ItemVisibility.Public }, Ct);
        await externalPortfolios.ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolioId, AddedProjectIds = [externalProject] }, Ct);

        long task = await member.QuickAddAsync(parentProject, "Wire endpoint");
        AssigneeLoads memberLoads = await member.Tasks.GetAssigneeLoadsAsync(task, Ct);

        Assert.True(memberLoads.OpenTasks.ContainsKey(member.Id));
        Assert.True(memberLoads.OpenTasks.ContainsKey(subMember.Id));
        Assert.False(memberLoads.OpenTasks.ContainsKey(externalMember.Id));
        Assert.False(memberLoads.OpenTasks.ContainsKey(guestInParent.Id));

        Assert.Empty((await workspace.Admin.Tasks.GetAssigneeLoadsAsync(task, Ct)).OpenTasks);

        await workspace.Admin.Teams.SetMemberAsync(new() { TeamId = parent, PersonId = workspace.Admin.Id, Role = TeamRole.Member }, Ct);
        AssigneeLoads adminLoads = await workspace.Admin.Tasks.GetAssigneeLoadsAsync(task, Ct);
        Assert.Equal(1, adminLoads.OpenTasks[externalMember.Id]);
        Assert.True(adminLoads.OpenTasks.ContainsKey(guestInParent.Id));
    }

    [Fact]
    public async Task Guests_non_assigners_and_non_readers_receive_no_counts_or_unknown_task()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        long engineering = await workspace.CreateTeamAsync("Engineering");
        long other = await workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        TestWorkspace.Member member = await workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        TestWorkspace.Member guest = await workspace.AddPersonToAsync("Gus Farouk", (engineering, TeamRole.Guest));
        TestWorkspace.Member outsider = await workspace.AddPersonToAsync("Sara Nasser", (other, TeamRole.Lead));
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = engineering, IsLeadOnly = true }, Ct);

        long publicProject = await lead.CreateProjectAsync("Core", engineering);
        long privateProject = await lead.CreateProjectAsync("Secret", (engineering, ItemVisibility.Private));
        long publicTask = await lead.QuickAddAsync(publicProject, "Public task");
        long privateTask = await lead.QuickAddAsync(privateProject, "Private task");

        AssigneeLoads memberLoads = await member.Tasks.GetAssigneeLoadsAsync(publicTask, Ct);
        Assert.Equal(AssigneeLoads.NONE.MemberCapacity, memberLoads.MemberCapacity);
        Assert.Empty(memberLoads.OpenTasks);

        AssigneeLoads guestLoads = await guest.Tasks.GetAssigneeLoadsAsync(publicTask, Ct);
        Assert.Empty(guestLoads.OpenTasks);

        RefusedException refused = await Assert.ThrowsAsync<RefusedException>(() => outsider.Tasks.GetAssigneeLoadsAsync(privateTask, Ct));
        Assert.Equal(Refusal.UnknownTask, refused.Reason);
    }
}

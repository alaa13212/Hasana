using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which Forms a team offers as its request types, who offers them, who sees them and what takes them off.</summary>
public sealed class OfferedFormTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task The_lead_and_Dispatchers_of_the_team_and_of_teams_above_offer_its_forms_and_nobody_else_does()
    {
        TestWorkspace.Member aboveDispatcher = await Cast.Workspace.AddPersonToAsync("Rana Aziz", (Cast.StudioId, TeamRole.Dispatcher));
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Gus Guest", (Cast.ArtId, TeamRole.Guest));
        long film = await Cast.Workspace.CreateTeamAsync("Film", Cast.StudioId);
        TestWorkspace.Member otherLead = await Cast.Workspace.AddPersonToAsync("Huda Karim", (film, TeamRole.Lead));
        long id = await Forms.OpenAsync();

        foreach (TestWorkspace.Member editor in new[] { Cast.Sami, Cast.Dina, Cast.Lina, aboveDispatcher })
        {
            await OfferAsync(editor, id);
            Assert.Equal([id], await OfferedToAsync(Cast.Omar));
            Assert.True((await Forms.Of(editor).GetFormAsync(id, Ct)).IsOffered);
            await TakeOffAsync(editor, id);
            Assert.Empty(await OfferedToAsync(Cast.Omar));
        }

        foreach (TestWorkspace.Member other in new[] { Cast.Mona, Cast.Omar, guest, otherLead })
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => OfferAsync(other, id));
    }

    [Fact]
    public async Task A_form_that_sends_to_another_team_or_to_nobody_is_not_offered()
    {
        long film = await Cast.Workspace.CreateTeamAsync("Film");
        long id = await Forms.OpenAsync();

        foreach (FormTarget target in new[] { new FormTarget(film), FormTarget.NOBODY })
        {
            await Forms.ChangeAsync(id, content => content.Target = target);
            await TestWorkspace.AssertRefusedAsync(Refusal.FormNotOfferable, () => OfferAsync(Cast.Dina, id));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => OfferAsync(Cast.Dina, TestWorkspace.UNKNOWN_ID));
        Assert.Empty(await OfferedToAsync(Cast.Omar));
    }

    [Fact]
    public async Task Sending_elsewhere_ends_the_offer_even_when_the_form_sends_to_its_Intake_again()
    {
        long id = await OfferNewAsync();
        await Forms.ChangeAsync(id, content => content.Name = "Banners");
        await Forms.ChangeAsync(id, content => content.Target = new FormTarget(Cast.ArtId));
        Assert.Equal([id], await OfferedToAsync(Cast.Omar));

        await Forms.ChangeAsync(id, content => content.Target = FormTarget.NOBODY);
        Assert.Empty(await OfferedToAsync(Cast.Omar));
        await Forms.ChangeAsync(id, content => content.Target = FormTarget.OWN_INTAKE);

        Assert.Empty(await OfferedToAsync(Cast.Omar));
        Assert.False(Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms).IsOffered);
    }

    [Fact]
    public async Task A_closed_form_leaves_the_offered_ones_and_returns_when_it_opens_to_the_same_Intake()
    {
        long kept = await OfferNewAsync();
        long moved = await OfferNewAsync();

        await SetOpenAsync(kept, false);
        await SetOpenAsync(moved, false);
        Assert.Empty(await OfferedToAsync(Cast.Omar));
        Assert.False(await Forms.Of(Cast.Omar).HasOfferedFormsAsync(Ct));
        await Forms.ChangeAsync(moved, content => content.Target = FormTarget.NOBODY);
        await SetOpenAsync(kept, true);
        await SetOpenAsync(moved, true);

        Assert.Equal([kept], await OfferedToAsync(Cast.Omar));
        Assert.True(await Forms.Of(Cast.Omar).HasOfferedFormsAsync(Ct));
    }

    [Fact]
    public async Task A_completed_archived_or_deleted_projects_forms_are_not_offered_until_it_returns()
    {
        long id = await OfferNewAsync();
        IDeletionService deletion = Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);

        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId, IsArchived = true }, Ct);
        Assert.Empty(await OfferedToAsync(Cast.Omar));
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId }, Ct);
        Assert.Equal([id], await OfferedToAsync(Cast.Omar));

        await Cast.Workspace.Server.Api<IStatusUpdateService>(Cast.Mona.Browser).PostAsync(
            new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Done", CurrentProgress = "Shipped" }, Ct);
        Assert.Empty(await OfferedToAsync(Cast.Omar));
        await Cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = Cast.ProjectId }, Ct);
        Assert.Equal([id], await OfferedToAsync(Cast.Omar));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(Cast.ProjectId, Ct);
        Assert.Empty(await OfferedToAsync(Cast.Omar));
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId }, Ct);
        Assert.Equal([id], await OfferedToAsync(Cast.Omar));
    }

    [Fact]
    public async Task The_offered_forms_of_every_team_are_grouped_by_team_and_those_of_one_team_are_its_own_alone()
    {
        long banner = await OfferNewAsync();
        await Forms.OpenAsync();
        long film = await Cast.Workspace.CreateTeamAsync("Film", Cast.StudioId);
        TestWorkspace.Member lead = await Cast.Workspace.AddPersonToAsync("Huda Karim", (film, TeamRole.Lead));
        long trailers = await lead.CreateProjectAsync("Trailers", film);
        IFormService forms = Forms.Of(lead);
        long trailer = await forms.CreateFormAsync(new NewFormForm { ProjectId = trailers, Name = "Trailer" }, Ct);
        long clip = await forms.CreateFormAsync(new NewFormForm { ProjectId = trailers, Name = "Clip" }, Ct);
        foreach (long id in new[] { trailer, clip })
        {
            await OfferAsync(lead, id);
            await forms.SetAudienceAsync(new FormAudienceForm { FormId = id, Audience = FormAudience.Organisation }, Ct);
        }

        Assert.Equal(
            [new OfferedForm(banner, "Banner request", Cast.ArtId, "Art"), new OfferedForm(clip, "Clip", film, "Film"), new OfferedForm(trailer, "Trailer", film, "Film")],
            (await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct)).Select(form => form with { LinkKey = Guid.Empty }));
        Assert.Equal([clip, trailer], await OfferedToAsync(Cast.Omar, film));
        Assert.Empty(await OfferedToAsync(Cast.Omar, Cast.StudioId));
    }

    [Fact]
    public async Task An_offered_form_tells_the_start_of_its_introduction_in_plain_words()
    {
        long id = await OfferNewAsync();
        await Forms.ChangeAsync(id, content => content.Introduction = "Ask **early**.\n\n" + string.Join(' ', Enumerable.Repeat("word", 200)));

        string introduction = Assert.Single(await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct)).Introduction;

        Assert.StartsWith("Ask early.", introduction, StringComparison.Ordinal);
        Assert.InRange(introduction.Length, 100, 241);
    }

    [Fact]
    public async Task A_guest_sends_the_offered_form_of_a_private_project_they_may_not_read()
    {
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Gus Guest", (Cast.StudioId, TeamRole.Guest));
        long hidden = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long id = await OfferNewAsync(hidden);

        Assert.True(await Forms.Of(guest).HasOfferedFormsAsync(Ct));
        OfferedForm offered = Assert.Single(await Forms.Of(guest).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct));
        Assert.Equal((id, "Banner request"), (offered.Id, (await Forms.Of(guest).GetOpenFormAsync(offered.LinkKey, Ct)).Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Forms.Of(guest).GetFormsAsync(hidden, Ct));

        long task = await Forms.SendAsync((guest, id, "A banner"));

        Assert.Equal(("Gus Guest", "Art", null), await ReadAsync());

        async Task<(string, string, string?)> ReadAsync()
        {
            TaskDetail detail = await guest.Tasks.GetTaskAsync(task, Ct);
            return (detail.Requester!.Name, detail.AssigneeTeam!.Name, detail.ProjectName);
        }
    }

    [Fact]
    public async Task Project_activity_records_a_form_offered_and_taken_off_by_hand_and_by_sending_elsewhere()
    {
        long id = await OfferNewAsync();
        await OfferAsync(Cast.Sami, id);
        await TakeOffAsync(Cast.Sami, id);
        await TakeOffAsync(Cast.Sami, id);
        await OfferAsync(Cast.Dina, id);
        await Forms.ChangeAsync(id, content => content.Target = FormTarget.NOBODY);
        await Forms.ChangeAsync(id, content => content.Target = FormTarget.OWN_INTAKE);

        IReadOnlyList<ProjectActivityView> activity = await Cast.Workspace.Server.Api<IProjectOverviewService>(Cast.Mona.Browser).GetActivityAsync(Cast.ProjectId, Ct);
        Assert.Equal(
            [
                (ProjectActivityKind.FormOffered, "Banner request", "Dina Saleh"),
                (ProjectActivityKind.FormTakenOffIntake, "Banner request", "Sami Nasser"),
                (ProjectActivityKind.FormOffered, "Banner request", "Dina Saleh"),
                (ProjectActivityKind.FormTakenOffIntake, "Banner request", "Dina Saleh"),
            ],
            activity.Reverse().Where(entry => entry.Kind is ProjectActivityKind.FormOffered or ProjectActivityKind.FormTakenOffIntake)
                .Select(entry => (entry.Kind, entry.ToLabelOrName, entry.Actor.Name)));
    }

    [Fact]
    public async Task Whatever_changes_the_offered_forms_reaches_those_watching_the_teams_Intake()
    {
        long id = await Forms.OpenAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Intake, Cast.ArtId), signal.SignalAsync);

        await Forms.ChangeAsync(id, content => content.AfterSending = "Thanks");
        await signal.AssertNoneAsync();
        await OfferAsync(Cast.Dina, id);
        await signal.WaitAsync();
        await SetOpenAsync(id, false);
        await signal.WaitAsync();
        await SetOpenAsync(id, true);
        await signal.WaitAsync();
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId, IsArchived = true }, Ct);
        await signal.WaitAsync();
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = Cast.ProjectId }, Ct);
        await signal.WaitAsync();
        await TakeOffAsync(Cast.Dina, id);
        await signal.WaitAsync();
        await OfferAsync(Cast.Dina, id);
        await signal.WaitAsync();
        await Forms.ChangeAsync(id, content => content.Target = FormTarget.NOBODY);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Offering_a_form_while_it_is_made_to_send_elsewhere_never_leaves_it_offered()
    {
        long id = await Forms.OpenAsync();
        FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        content.Target = FormTarget.NOBODY;

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => OfferAsync(Cast.Sami, id)),
            TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Dina).SaveFormAsync(content, Ct)));

        Assert.Contains(outcomes[0], new Refusal?[] { null, Refusal.FormNotOfferable });
        Assert.Null(outcomes[1]);
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((FormTarget.NOBODY, false), (form.Target, form.IsOffered));
    }

    /// <summary>Has Dina open a Form and offer it.</summary>
    private async Task<long> OfferNewAsync(long? projectId = null)
    {
        long id = await Forms.OpenAsync(projectId: projectId);
        await OfferAsync(Cast.Dina, id);
        return id;
    }

    private Task OfferAsync(TestWorkspace.Member member, long formId) => Forms.Of(member).SetOfferedAsync(new FormOfferForm { FormId = formId, IsOffered = true }, Ct);

    private Task TakeOffAsync(TestWorkspace.Member member, long formId) => Forms.Of(member).SetOfferedAsync(new FormOfferForm { FormId = formId }, Ct);

    private Task SetOpenAsync(long formId, bool isOpen) => Forms.SetAudienceAsync(formId, isOpen ? FormAudience.Organisation : FormAudience.Nobody);

    /// <summary>The ids of the Offered forms <paramref name="member" /> finds, of the team with <paramref name="teamId" /> when it is given.</summary>
    private async Task<IReadOnlyList<long>> OfferedToAsync(TestWorkspace.Member member, long? teamId = null) =>
        (await Forms.Of(member).GetOfferedFormsAsync(new OfferedFormsQuery { TeamId = teamId }, Ct)).Select(form => form.Id).ToList();
}

using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deliverable kinds kept by teams, offered on a review request and checked against what each carries.</summary>
public sealed class DeliverableKindTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string FIGMA = "https://www.figma.com/file/abc123/hero";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;

    public async ValueTask InitializeAsync() => _cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Every_team_starts_with_a_Link_kind_that_is_on_and_a_GitHub_pull_request_kind_that_is_off()
    {
        IReadOnlyList<DeliverableKindView> kinds = (await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).DeliverableKinds;

        DeliverableKindView link = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindView pull = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.PullRequest);
        Assert.Equal((true, true, string.Empty), (link.IsOffered, link.IsBuiltIn, link.Name));
        Assert.Equal((false, true), (pull.IsOffered, pull.IsBuiltIn));
    }

    [Fact]
    public async Task A_lead_adds_changes_and_turns_off_kinds_and_nobody_else_may()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _cast.Mona.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct));
        DeliverableKindForm figma = Form("Figma file");
        figma.LinkHost = "https://www.Figma.com/files";
        figma.Icon = DeliverableIcon.Design;

        await _cast.Lina.Teams.SaveDeliverableKindAsync(figma, Ct);

        DeliverableKindView made = KindNamed(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), "Figma file");
        Assert.Equal(("figma.com", DeliverableIcon.Design, true, false), (made.LinkHost, made.Icon, made.IsOffered, made.IsBuiltIn));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableKindName, () => _cast.Lina.Teams.SaveDeliverableKindAsync(Form("figma FILE"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLinkHost, () => _cast.Lina.Teams.SaveDeliverableKindAsync(HostForm("Odd", "not a host"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableKindName, () => _cast.Lina.Teams.SaveDeliverableKindAsync(Form(" "), Ct));
        DeliverableKindForm pull = Form("Mine");
        pull.Carries = DeliverableCarries.PullRequest;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindNotAddable, () => _cast.Lina.Teams.SaveDeliverableKindAsync(pull, Ct));

        DeliverableKindForm renamed = HostForm("Design file", "figma.com");
        renamed.Id = made.Id;
        renamed.Carries = DeliverableCarries.File;
        renamed.IsOffered = false;
        await _cast.Lina.Teams.SaveDeliverableKindAsync(renamed, Ct);

        DeliverableKindView changed = KindNamed(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), "Design file");
        Assert.Equal((DeliverableCarries.Link, false), (changed.Carries, changed.IsOffered));
        Assert.Empty((await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).Changes);
    }

    [Fact]
    public async Task The_built_in_Link_kind_may_be_renamed_and_turned_off()
    {
        DeliverableKindView link = (await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form("Web page");
        form.Id = link.Id;
        form.IsOffered = false;

        await _cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);

        DeliverableKindView changed = KindNamed(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), "Web page");
        Assert.Equal((link.Id, false, true), (changed.Id, changed.IsOffered, changed.IsBuiltIn));
    }

    [Fact]
    public async Task A_built_in_kind_saved_with_no_name_keeps_Hasanas_and_a_renamed_one_may_go_back()
    {
        DeliverableKindView link = (await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form(string.Empty);
        form.Id = link.Id;
        form.IsOffered = false;
        await _cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), link.Id));

        form.Name = "Web page";
        await _cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal(("Web page", false), Pair(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), link.Id));

        form.Name = " ";
        await _cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), link.Id));
    }

    [Fact]
    public async Task Teams_below_inherit_kinds_and_change_them_only_on_the_owning_team()
    {
        TestWorkspace.Member head = await _cast.Workspace.AddPersonToAsync("Dana Omar", (_cast.StudioId, TeamRole.Lead));
        DeliverableKindForm deck = Form("Brand deck");
        deck.TeamId = _cast.StudioId;
        deck.Carries = DeliverableCarries.File;
        await head.Teams.SaveDeliverableKindAsync(deck, Ct);

        DeliverableKindView inherited = KindNamed(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), "Brand deck");

        Assert.Equal((_cast.StudioId, "Studio"), (inherited.TeamId, inherited.TeamName));
        DeliverableKindForm change = Form("Brand deck");
        change.Id = inherited.Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _cast.Lina.Teams.SaveDeliverableKindAsync(change, Ct));
        Assert.DoesNotContain("Brand deck", (await _cast.Rami.Teams.GetPoliciesAsync(_cast.EngineeringId, Ct)).DeliverableKinds.Select(kind => kind.Name));
        Assert.Contains(inherited.Id, (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Kinds.Select(kind => kind.Id));
    }

    [Fact]
    public async Task A_task_offers_the_kinds_turned_on_by_the_teams_its_Requester_is_in()
    {
        await _cast.Lina.Teams.SaveDeliverableKindAsync(HostForm("Figma file", "figma.com"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveDeliverableKindAsync(code, Ct);
        DeliverableKindForm off = Form("Old format");
        off.IsOffered = false;
        await _cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);

        IReadOnlyList<DeliverableKindView> offered = (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Kinds;

        Assert.Equal([string.Empty, "Figma file"], offered.Select(kind => kind.Name).Order().ToArray());
        Assert.All(offered, kind => Assert.Equal(_cast.ArtId, kind.TeamId));
    }

    [Fact]
    public async Task A_task_handed_off_offers_the_kinds_of_the_team_it_was_handed_from()
    {
        await _cast.Lina.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveDeliverableKindAsync(code, Ct);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.HandOffAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AssignAsync(_cast.TaskId, _cast.Omar.Id);

        IReadOnlyList<DeliverableKindView> offered = (await _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Kinds;

        Assert.Contains("Figma file", offered.Select(kind => kind.Name));
        Assert.DoesNotContain("Code review", offered.Select(kind => kind.Name));
    }

    [Fact]
    public async Task A_link_is_checked_against_its_kind_and_shown_with_the_kind()
    {
        long figma = await DefineAsync(HostForm("Figma file", "figma.com"));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableLink, () => AskAsync(Linked(figma, " ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidDeliverableLink, () => AskAsync(Linked(figma, "figma.com/file/abc")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableLinkWrongHost, () => AskAsync(Linked(figma, "https://example.com/file/abc")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableLinkWrongHost, () => AskAsync(Linked(figma, "https://notfigma.com/file/abc")));
        Assert.Null((await DetailAsync()).Review);

        await AskAsync(Linked(figma, $" {FIGMA} "));

        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((figma, "Figma file", DeliverableCarries.Link, DeliverableIcon.Link, FIGMA), (asked.Kind!.Id, asked.Kind.Name, asked.Kind.Carries, asked.Kind.Icon, asked.Link));
    }

    [Fact]
    public async Task A_subdomain_of_the_host_is_accepted_and_any_host_is_taken_where_none_is_named()
    {
        long figma = await DefineAsync(HostForm("Figma file", "figma.com"));
        long link = await _cast.Workspace.KindIdAsync(_cast.ArtId, DeliverableCarries.Link);

        await AskAsync(Linked(figma, "https://embed.figma.com/design/xyz"));

        Assert.Equal("https://embed.figma.com/design/xyz", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        long another = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Another sketch");
        await AskAsync(another, Linked(link, "https://example.com/anything"));
    }

    [Fact]
    public async Task A_deliverable_carries_only_what_its_kind_carries()
    {
        long file = await DefineAsync(FileForm("Brand deck"));
        long pull = await _cast.Workspace.KindIdAsync(_cast.ArtId, DeliverableCarries.PullRequest);

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(Linked(file, "https://example.com/deck")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(new DeliverableForm { Link = "https://example.com/deck", ReviewerIds = [_cast.Huda.Id] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(new DeliverableForm { KindId = pull, ReviewerIds = [_cast.Huda.Id] }));

        await AskAsync(new DeliverableForm { KindId = file, ReviewerIds = [_cast.Huda.Id] });

        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((DeliverableCarries.File, string.Empty), (asked.Kind!.Carries, asked.Link));
    }

    [Fact]
    public async Task A_kind_that_is_off_or_belongs_to_another_team_is_not_offered_but_keeps_showing_on_what_was_asked()
    {
        DeliverableKindForm engineering = Form("Code review");
        engineering.TeamId = _cast.EngineeringId;
        await _cast.Rami.Teams.SaveDeliverableKindAsync(engineering, Ct);
        long foreign = (await _cast.Rami.Teams.GetPoliciesAsync(_cast.EngineeringId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Code review").Id;
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        DeliverableKindForm off = Form("Figma file");
        off.Id = figma;
        off.IsOffered = false;

        await _cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);

        Assert.DoesNotContain(figma, (await _cast.Mona.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Kinds.Select(kind => kind.Id));
        Assert.Equal(("Figma file", FIGMA), (Assert.Single((await DetailAsync()).Review!.Deliverables).Kind!.Name, Assert.Single((await DetailAsync()).Review!.Deliverables).Link));
        long another = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Another sketch");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(another, Linked(figma, FIGMA)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(another, Linked(foreign, FIGMA)));
    }

    [Fact]
    public async Task The_link_may_be_changed_when_the_next_round_is_asked_and_by_changing_the_request()
    {
        long figma = await DefineAsync(HostForm("Figma file", "figma.com"));
        await AskAsync(Linked(figma, FIGMA));
        await SendBackAsync();
        long id = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableLinkWrongHost, () => ResubmitAsync(id, "https://example.com/file"));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableLink, () => ResubmitAsync(id, " "));
        await ResubmitAsync(id, "https://www.figma.com/file/second");

        DeliverableView second = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(("https://www.figma.com/file/second", 2), (second.Link, second.Rounds.Count));
        DeliverableForm change = new() { Id = id, Link = "https://www.figma.com/file/third", ReviewerIds = [_cast.Huda.Id] };
        await _cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [change] }, Ct);
        Assert.Equal("https://www.figma.com/file/third", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
    }

    [Fact]
    public async Task A_next_round_keeps_the_link_when_none_is_sent_and_takes_none_for_a_deliverable_without_one()
    {
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        await SendBackAsync();
        long id = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;

        await _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = id }, Ct);

        Assert.Equal(FIGMA, Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        long another = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Another sketch");
        await AskAsync(another, new DeliverableForm { ReviewerIds = [_cast.Huda.Id] });
        await SendBackAsync(another);
        long plain = Assert.Single((await DetailAsync(another)).Review!.Deliverables).Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther,
            () => _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = another, DeliverableId = plain, Link = "https://example.com/x" }, Ct));
    }

    [Fact]
    public async Task A_Review_type_preselects_a_kind_of_its_team_that_carries_a_link_or_a_file()
    {
        long figma = await DefineAsync(Form("Figma file"));
        long pull = await _cast.Workspace.KindIdAsync(_cast.ArtId, DeliverableCarries.PullRequest);
        ReviewTypeForm type = new() { TeamId = _cast.ArtId, Name = "Art check", DeliverableKindId = pull };
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _cast.Lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = long.MaxValue;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _cast.Lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = figma;
        await _cast.Lina.Teams.SaveReviewTypeAsync(type, Ct);
        await _cast.Lina.AssignAsync(_cast.TaskId, _cast.Mona.Id);
        await _cast.Mona.HandOffAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AssignAsync(_cast.TaskId, _cast.Omar.Id);

        OfferedReviewType offered = Assert.Single((await _cast.Omar.Reviews.GetRequestOptionsAsync(_cast.TaskId, Ct)).Types!);

        Assert.Equal(figma, offered.DeliverableKindId);
        await _cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _cast.TaskId,
            Deliverables = [new DeliverableForm { TypeId = offered.Id, KindId = figma, Link = FIGMA, ReviewerIds = [_cast.Mona.Id] }],
        }, Ct);
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(("Art check", figma, FIGMA), (asked.Name, asked.Kind!.Id, asked.Link));
    }

    private static DeliverableForm Linked(long kindId, string link) => new() { KindId = kindId, Link = link, ReviewerIds = [] };

    private DeliverableKindForm Form(string name) => new() { TeamId = _cast.ArtId, Name = name };

    private DeliverableKindForm HostForm(string name, string host) => new() { TeamId = _cast.ArtId, Name = name, LinkHost = host };

    private DeliverableKindForm FileForm(string name) => new() { TeamId = _cast.ArtId, Name = name, Carries = DeliverableCarries.File };

    private static (string Name, bool IsOffered) Pair(TeamPolicies policies, long kindId)
    {
        DeliverableKindView kind = policies.DeliverableKinds.Single(candidate => candidate.Id == kindId);
        return (kind.Name, kind.IsOffered);
    }

    private static DeliverableKindView KindNamed(TeamPolicies policies, string name) => Assert.Single(policies.DeliverableKinds, kind => kind.Name == name);

    private async Task<long> DefineAsync(DeliverableKindForm form)
    {
        await _cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        return KindNamed(await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct), form.Name).Id;
    }

    private Task AskAsync(DeliverableForm deliverable) => AskAsync(_cast.TaskId, deliverable);

    /// <summary>Mona asks Huda, unless <paramref name="deliverable" /> names its reviewers, to approve task <paramref name="taskId" /> for it.</summary>
    private Task AskAsync(long taskId, DeliverableForm deliverable)
    {
        if (deliverable.ReviewerIds.Count == 0)
            deliverable.ReviewerIds = [_cast.Huda.Id];

        return _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [deliverable] }, Ct);
    }

    private Task ResubmitAsync(long deliverableId, string link) =>
        _cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _cast.TaskId, DeliverableId = deliverableId, Link = link }, Ct);

    private Task SendBackAsync() => SendBackAsync(_cast.TaskId);

    private async Task SendBackAsync(long taskId)
    {
        DeliverableView deliverable = Assert.Single((await DetailAsync(taskId)).Review!.Deliverables);
        await _cast.Huda.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = taskId,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = Verdict.RequestChanges,
            Comment = "Redo the sky",
        }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => DetailAsync(_cast.TaskId);

    private Task<TaskDetail> DetailAsync(long taskId) => _cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
}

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

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _rami = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _engineering;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _rami = await _workspace.AddPersonToAsync("Rami Aziz", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Every_team_starts_with_a_Link_kind_that_is_on_and_a_GitHub_pull_request_kind_that_is_off()
    {
        IReadOnlyList<DeliverableKindView> kinds = (await _lina.Teams.GetPoliciesAsync(_art, Ct)).DeliverableKinds;

        DeliverableKindView link = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindView pull = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.PullRequest);
        Assert.Equal((true, true, string.Empty), (link.IsOffered, link.IsBuiltIn, link.Name));
        Assert.Equal((false, true), (pull.IsOffered, pull.IsBuiltIn));
    }

    [Fact]
    public async Task A_lead_adds_changes_and_turns_off_kinds_and_nobody_else_may()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => _mona.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct));
        DeliverableKindForm figma = Form("Figma file");
        figma.LinkHost = "https://www.Figma.com/files";
        figma.Icon = DeliverableIcon.Design;

        await _lina.Teams.SaveDeliverableKindAsync(figma, Ct);

        DeliverableKindView made = KindNamed(await _lina.Teams.GetPoliciesAsync(_art, Ct), "Figma file");
        Assert.Equal(("figma.com", DeliverableIcon.Design, true, false), (made.LinkHost, made.Icon, made.IsOffered, made.IsBuiltIn));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableKindName, () => _lina.Teams.SaveDeliverableKindAsync(Form("figma FILE"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLinkHost, () => _lina.Teams.SaveDeliverableKindAsync(HostForm("Odd", "not a host"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableKindName, () => _lina.Teams.SaveDeliverableKindAsync(Form(" "), Ct));
        DeliverableKindForm pull = Form("Mine");
        pull.Carries = DeliverableCarries.PullRequest;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindNotAddable, () => _lina.Teams.SaveDeliverableKindAsync(pull, Ct));

        DeliverableKindForm renamed = HostForm("Design file", "figma.com");
        renamed.Id = made.Id;
        renamed.Carries = DeliverableCarries.File;
        renamed.IsOffered = false;
        await _lina.Teams.SaveDeliverableKindAsync(renamed, Ct);

        DeliverableKindView changed = KindNamed(await _lina.Teams.GetPoliciesAsync(_art, Ct), "Design file");
        Assert.Equal((DeliverableCarries.Link, false), (changed.Carries, changed.IsOffered));
        Assert.Empty((await _lina.Teams.GetPoliciesAsync(_art, Ct)).Changes);
    }

    [Fact]
    public async Task The_built_in_Link_kind_may_be_renamed_and_turned_off()
    {
        DeliverableKindView link = (await _lina.Teams.GetPoliciesAsync(_art, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form("Web page");
        form.Id = link.Id;
        form.IsOffered = false;

        await _lina.Teams.SaveDeliverableKindAsync(form, Ct);

        DeliverableKindView changed = KindNamed(await _lina.Teams.GetPoliciesAsync(_art, Ct), "Web page");
        Assert.Equal((link.Id, false, true), (changed.Id, changed.IsOffered, changed.IsBuiltIn));
    }

    [Fact]
    public async Task A_built_in_kind_saved_with_no_name_keeps_Hasanas_and_a_renamed_one_may_go_back()
    {
        DeliverableKindView link = (await _lina.Teams.GetPoliciesAsync(_art, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form(string.Empty);
        form.Id = link.Id;
        form.IsOffered = false;
        await _lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await _lina.Teams.GetPoliciesAsync(_art, Ct), link.Id));

        form.Name = "Web page";
        await _lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal(("Web page", false), Pair(await _lina.Teams.GetPoliciesAsync(_art, Ct), link.Id));

        form.Name = " ";
        await _lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await _lina.Teams.GetPoliciesAsync(_art, Ct), link.Id));
    }

    [Fact]
    public async Task Teams_below_inherit_kinds_and_change_them_only_on_the_owning_team()
    {
        TestWorkspace.Member head = await _workspace.AddPersonToAsync("Dana Omar", (_studio, TeamRole.Lead));
        DeliverableKindForm deck = Form("Brand deck");
        deck.TeamId = _studio;
        deck.Carries = DeliverableCarries.File;
        await head.Teams.SaveDeliverableKindAsync(deck, Ct);

        DeliverableKindView inherited = KindNamed(await _lina.Teams.GetPoliciesAsync(_art, Ct), "Brand deck");

        Assert.Equal((_studio, "Studio"), (inherited.TeamId, inherited.TeamName));
        DeliverableKindForm change = Form("Brand deck");
        change.Id = inherited.Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _lina.Teams.SaveDeliverableKindAsync(change, Ct));
        Assert.DoesNotContain("Brand deck", (await _rami.Teams.GetPoliciesAsync(_engineering, Ct)).DeliverableKinds.Select(kind => kind.Name));
        Assert.Contains(inherited.Id, (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds.Select(kind => kind.Id));
    }

    [Fact]
    public async Task A_task_offers_the_kinds_turned_on_by_the_teams_its_Requester_is_in()
    {
        await _lina.Teams.SaveDeliverableKindAsync(HostForm("Figma file", "figma.com"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = _engineering;
        await _rami.Teams.SaveDeliverableKindAsync(code, Ct);
        DeliverableKindForm off = Form("Old format");
        off.IsOffered = false;
        await _lina.Teams.SaveDeliverableKindAsync(off, Ct);

        IReadOnlyList<DeliverableKindView> offered = (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds;

        Assert.Equal([string.Empty, "Figma file"], offered.Select(kind => kind.Name).Order().ToArray());
        Assert.All(offered, kind => Assert.Equal(_art, kind.TeamId));
    }

    [Fact]
    public async Task A_task_handed_off_offers_the_kinds_of_the_team_it_was_handed_from()
    {
        await _lina.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = _engineering;
        await _rami.Teams.SaveDeliverableKindAsync(code, Ct);
        await _lina.AssignAsync(_task, _mona.Id);
        await _mona.HandOffAsync(_task, _engineering);
        await _rami.AssignAsync(_task, _omar.Id);

        IReadOnlyList<DeliverableKindView> offered = (await _omar.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds;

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
        long link = await _workspace.KindIdAsync(_art, DeliverableCarries.Link);

        await AskAsync(Linked(figma, "https://embed.figma.com/design/xyz"));

        Assert.Equal("https://embed.figma.com/design/xyz", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        _task = await _mona.QuickAddAsync(_project, "Another sketch");
        await AskAsync(Linked(link, "https://example.com/anything"));
    }

    [Fact]
    public async Task A_deliverable_carries_only_what_its_kind_carries()
    {
        long file = await DefineAsync(FileForm("Brand deck"));
        long pull = await _workspace.KindIdAsync(_art, DeliverableCarries.PullRequest);

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(Linked(file, "https://example.com/deck")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(new DeliverableForm { Link = "https://example.com/deck", ReviewerIds = [_huda.Id] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(new DeliverableForm { KindId = pull, ReviewerIds = [_huda.Id] }));

        await AskAsync(new DeliverableForm { KindId = file, ReviewerIds = [_huda.Id] });

        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((DeliverableCarries.File, string.Empty), (asked.Kind!.Carries, asked.Link));
    }

    [Fact]
    public async Task A_kind_that_is_off_or_belongs_to_another_team_is_not_offered_but_keeps_showing_on_what_was_asked()
    {
        DeliverableKindForm engineering = Form("Code review");
        engineering.TeamId = _engineering;
        await _rami.Teams.SaveDeliverableKindAsync(engineering, Ct);
        long foreign = (await _rami.Teams.GetPoliciesAsync(_engineering, Ct)).DeliverableKinds.Single(kind => kind.Name == "Code review").Id;
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        DeliverableKindForm off = Form("Figma file");
        off.Id = figma;
        off.IsOffered = false;

        await _lina.Teams.SaveDeliverableKindAsync(off, Ct);

        Assert.DoesNotContain(figma, (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds.Select(kind => kind.Id));
        Assert.Equal(("Figma file", FIGMA), (Assert.Single((await DetailAsync()).Review!.Deliverables).Kind!.Name, Assert.Single((await DetailAsync()).Review!.Deliverables).Link));
        _task = await _mona.QuickAddAsync(_project, "Another sketch");
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(Linked(figma, FIGMA)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(Linked(foreign, FIGMA)));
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
        DeliverableForm change = new() { Id = id, Link = "https://www.figma.com/file/third", ReviewerIds = [_huda.Id] };
        await _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [change] }, Ct);
        Assert.Equal("https://www.figma.com/file/third", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
    }

    [Fact]
    public async Task A_next_round_keeps_the_link_when_none_is_sent_and_takes_none_for_a_deliverable_without_one()
    {
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        await SendBackAsync();
        long id = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;

        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = id }, Ct);

        Assert.Equal(FIGMA, Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        _task = await _mona.QuickAddAsync(_project, "Another sketch");
        await AskAsync(new DeliverableForm { ReviewerIds = [_huda.Id] });
        await SendBackAsync();
        long plain = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => ResubmitAsync(plain, "https://example.com/x"));
    }

    [Fact]
    public async Task A_Review_type_preselects_a_kind_of_its_team_that_carries_a_link_or_a_file()
    {
        long figma = await DefineAsync(Form("Figma file"));
        long pull = await _workspace.KindIdAsync(_art, DeliverableCarries.PullRequest);
        ReviewTypeForm type = new() { TeamId = _art, Name = "Art check", DeliverableKindId = pull };
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = long.MaxValue;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = figma;
        await _lina.Teams.SaveReviewTypeAsync(type, Ct);
        await _lina.AssignAsync(_task, _mona.Id);
        await _mona.HandOffAsync(_task, _engineering);
        await _rami.AssignAsync(_task, _omar.Id);

        OfferedReviewType offered = Assert.Single((await _omar.Reviews.GetRequestOptionsAsync(_task, Ct)).Types!);

        Assert.Equal(figma, offered.DeliverableKindId);
        await _omar.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = _task,
            Deliverables = [new DeliverableForm { TypeId = offered.Id, KindId = figma, Link = FIGMA, ReviewerIds = [_mona.Id] }],
        }, Ct);
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(("Art check", figma, FIGMA), (asked.Name, asked.Kind!.Id, asked.Link));
    }

    private static DeliverableForm Linked(long kindId, string link) => new() { KindId = kindId, Link = link, ReviewerIds = [] };

    private DeliverableKindForm Form(string name) => new() { TeamId = _art, Name = name };

    private DeliverableKindForm HostForm(string name, string host) => new() { TeamId = _art, Name = name, LinkHost = host };

    private DeliverableKindForm FileForm(string name) => new() { TeamId = _art, Name = name, Carries = DeliverableCarries.File };

    private static (string Name, bool IsOffered) Pair(TeamPolicies policies, long kindId)
    {
        DeliverableKindView kind = policies.DeliverableKinds.Single(candidate => candidate.Id == kindId);
        return (kind.Name, kind.IsOffered);
    }

    private static DeliverableKindView KindNamed(TeamPolicies policies, string name) => Assert.Single(policies.DeliverableKinds, kind => kind.Name == name);

    private async Task<long> DefineAsync(DeliverableKindForm form)
    {
        await _lina.Teams.SaveDeliverableKindAsync(form, Ct);
        return KindNamed(await _lina.Teams.GetPoliciesAsync(_art, Ct), form.Name).Id;
    }

    private Task AskAsync(DeliverableForm deliverable)
    {
        if (deliverable.ReviewerIds.Count == 0)
            deliverable.ReviewerIds = [_huda.Id];

        return _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [deliverable] }, Ct);
    }

    private Task ResubmitAsync(long deliverableId, string link) =>
        _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = deliverableId, Link = link }, Ct);

    private async Task SendBackAsync()
    {
        DeliverableView deliverable = Assert.Single((await DetailAsync()).Review!.Deliverables);
        await _huda.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = _task,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = Verdict.RequestChanges,
            Comment = "Redo the sky",
        }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);
}

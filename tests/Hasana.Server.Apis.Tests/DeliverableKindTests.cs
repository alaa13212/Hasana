using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deliverable kinds kept by teams, offered on a review request and checked against what each carries.</summary>
public sealed class DeliverableKindTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    private const string FIGMA = "https://www.figma.com/file/abc123/hero";

    [Fact]
    public async Task Every_team_starts_with_a_Link_kind_that_is_on_and_a_GitHub_pull_request_kind_that_is_off()
    {
        IReadOnlyList<DeliverableKindView> kinds = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds;

        DeliverableKindView link = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindView pull = Assert.Single(kinds, kind => kind.Carries == DeliverableCarries.PullRequest);
        Assert.Equal((true, true, string.Empty), (link.IsOffered, link.IsBuiltIn, link.Name));
        Assert.Equal((false, true), (pull.IsOffered, pull.IsBuiltIn));
    }

    [Fact]
    public async Task A_lead_adds_changes_and_turns_off_kinds_and_nobody_else_may()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => Cast.Mona.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct));
        DeliverableKindForm figma = Form("Figma file");
        figma.LinkHost = "https://www.Figma.com/files";
        figma.Icon = DeliverableIcon.Design;

        await Cast.Lina.Teams.SaveDeliverableKindAsync(figma, Ct);

        DeliverableKindView made = KindNamed(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), "Figma file");
        Assert.Equal(("figma.com", DeliverableIcon.Design, true, false), (made.LinkHost, made.Icon, made.IsOffered, made.IsBuiltIn));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateDeliverableKindName, () => Cast.Lina.Teams.SaveDeliverableKindAsync(Form("figma FILE"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidLinkHost, () => Cast.Lina.Teams.SaveDeliverableKindAsync(HostForm("Odd", "not a host"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDeliverableKindName, () => Cast.Lina.Teams.SaveDeliverableKindAsync(Form(" "), Ct));
        DeliverableKindForm pull = Form("Mine");
        pull.Carries = DeliverableCarries.PullRequest;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindNotAddable, () => Cast.Lina.Teams.SaveDeliverableKindAsync(pull, Ct));

        DeliverableKindForm renamed = HostForm("Design file", "figma.com");
        renamed.Id = made.Id;
        renamed.Carries = DeliverableCarries.File;
        renamed.IsOffered = false;
        await Cast.Lina.Teams.SaveDeliverableKindAsync(renamed, Ct);

        DeliverableKindView changed = KindNamed(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), "Design file");
        Assert.Equal((DeliverableCarries.Link, false), (changed.Carries, changed.IsOffered));
        Assert.Empty((await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).Changes);
    }

    [Fact]
    public async Task The_built_in_Link_kind_may_be_renamed_and_turned_off()
    {
        DeliverableKindView link = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form("Web page");
        form.Id = link.Id;
        form.IsOffered = false;

        await Cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);

        DeliverableKindView changed = KindNamed(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), "Web page");
        Assert.Equal((link.Id, false, true), (changed.Id, changed.IsOffered, changed.IsBuiltIn));
    }

    [Fact]
    public async Task A_built_in_kind_saved_with_no_name_keeps_Hasanas_and_a_renamed_one_may_go_back()
    {
        DeliverableKindView link = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Carries == DeliverableCarries.Link);
        DeliverableKindForm form = Form(string.Empty);
        form.Id = link.Id;
        form.IsOffered = false;
        await Cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), link.Id));

        form.Name = "Web page";
        await Cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal(("Web page", false), Pair(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), link.Id));

        form.Name = " ";
        await Cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        Assert.Equal((string.Empty, false), Pair(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), link.Id));
    }

    [Fact]
    public async Task Teams_below_inherit_kinds_and_change_them_only_on_the_owning_team()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        DeliverableKindForm deck = Form("Brand deck");
        deck.TeamId = Cast.StudioId;
        deck.Carries = DeliverableCarries.File;
        await head.Teams.SaveDeliverableKindAsync(deck, Ct);

        DeliverableKindView inherited = KindNamed(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), "Brand deck");

        Assert.Equal((Cast.StudioId, "Studio"), (inherited.TeamId, inherited.TeamName));
        DeliverableKindForm change = Form("Brand deck");
        change.Id = inherited.Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Cast.Lina.Teams.SaveDeliverableKindAsync(change, Ct));
        Assert.DoesNotContain("Brand deck", (await Cast.Rami.Teams.GetPoliciesAsync(Cast.EngineeringId, Ct)).DeliverableKinds.Select(kind => kind.Name));
        Assert.Contains(inherited.Id, (await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Kinds.Select(kind => kind.Id));
    }

    [Fact]
    public async Task A_task_offers_the_kinds_turned_on_by_the_teams_its_Requester_is_in()
    {
        await Cast.Lina.Teams.SaveDeliverableKindAsync(HostForm("Figma file", "figma.com"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = Cast.EngineeringId;
        await Cast.Rami.Teams.SaveDeliverableKindAsync(code, Ct);
        DeliverableKindForm off = Form("Old format");
        off.IsOffered = false;
        await Cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);

        IReadOnlyList<DeliverableKindView> offered = (await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Kinds;

        Assert.Equal([string.Empty, "Figma file"], offered.Select(kind => kind.Name).Order().ToArray());
        Assert.All(offered, kind => Assert.Equal(Cast.ArtId, kind.TeamId));
    }

    [Fact]
    public async Task A_task_handed_off_offers_the_kinds_of_the_team_it_was_handed_from()
    {
        await Cast.Lina.Teams.SaveDeliverableKindAsync(Form("Figma file"), Ct);
        DeliverableKindForm code = Form("Code review");
        code.TeamId = Cast.EngineeringId;
        await Cast.Rami.Teams.SaveDeliverableKindAsync(code, Ct);
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        await Cast.Mona.HandOffAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);

        IReadOnlyList<DeliverableKindView> offered = (await Cast.Omar.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Kinds;

        Assert.Contains("Figma file", offered.Select(kind => kind.Name));
        Assert.DoesNotContain("Code review", offered.Select(kind => kind.Name));
    }

    [Fact]
    public async Task A_built_in_kind_a_team_never_saved_follows_the_team_above_until_it_saves_its_own()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        long studioLink = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.Link);
        long artLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Cast.Lina.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.ArtId, Name = "Art check", DeliverableKindId = artLink }, Ct);
        DeliverableKindForm above = new() { TeamId = Cast.StudioId, Id = studioLink, Name = "Web page" };
        await head.Teams.SaveDeliverableKindAsync(above, Ct);

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);
        TeamPolicies policies = await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct);
        DeliverableKindView inherited = KindNamed(policies, "Web page");
        Assert.Equal([studioLink], options.Kinds.Select(kind => kind.Id));
        Assert.Equal((studioLink, studioLink), (Assert.Single(options.Types).DeliverableKindId, Assert.Single(policies.ReviewTypes).DeliverableKindId));
        Assert.Equal((studioLink, artLink, "Studio"), (inherited.Id, inherited.OwnId, inherited.TeamName));

        DeliverableKindForm off = Form(string.Empty);
        off.Id = artLink;
        off.IsOffered = false;
        await Cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);

        Assert.Empty((await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Kinds);
        DeliverableKindView own = Assert.Single((await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds, kind => kind.Carries == DeliverableCarries.Link);
        Assert.Equal((artLink, null, false), (own.Id, own.OwnId, own.IsOffered));
    }

    [Fact]
    public async Task A_team_that_saved_a_built_in_kind_may_follow_the_team_above_again_with_the_teams_below_it()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        long below = await Cast.Workspace.CreateTeamAsync("Sketches", Cast.ArtId);
        long studioLink = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.Link);
        long artLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Cast.Lina.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.ArtId, Name = "Art check", DeliverableKindId = artLink }, Ct);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.StudioId, Id = studioLink, Name = "Web page" }, Ct);
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = artLink, Name = "Art page", LinkHost = "figma.com", Icon = DeliverableIcon.Design }, Ct);
        await AskAsync(Linked(artLink, FIGMA));
        Assert.True((await LinkKindAsync(Cast.ArtId)).IsSetByTeam);
        Assert.Equal(artLink, (await LinkKindAsync(below)).Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => Cast.Mona.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, artLink, Ct));
        await Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, artLink, Ct);

        TeamPolicies policies = await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct);
        DeliverableKindView followed = await LinkKindAsync(Cast.ArtId);
        Assert.True(policies.HasTeamAbove);
        Assert.Equal((studioLink, "Web page", studioLink), (followed.Id, followed.Name, (await LinkKindAsync(below)).Id));
        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Another sketch"), Ct);
        Assert.Equal([studioLink], options.Kinds.Select(kind => kind.Id));
        Assert.Equal((studioLink, studioLink), (Assert.Single(options.Types).DeliverableKindId, Assert.Single(policies.ReviewTypes).DeliverableKindId));
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(("Art page", DeliverableIcon.Design, FIGMA), (asked.Kind!.Name, asked.Kind.Icon, asked.Link));

        await Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, artLink, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind,
            () => Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = artLink, Name = "Late" }, Ct));
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = followed.OwnId, Name = "Art page" }, Ct);
        Assert.Equal((followed.OwnId, "Art page", string.Empty), ((long?)(await LinkKindAsync(Cast.ArtId)).Id, (await LinkKindAsync(Cast.ArtId)).Name, (await LinkKindAsync(Cast.ArtId)).LinkHost));
    }

    [Fact]
    public async Task A_review_type_form_opened_before_the_kind_was_given_up_still_saves_and_preselects_the_kind_that_counts()
    {
        long artLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = artLink, Name = "Art page" }, Ct);
        await Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, artLink, Ct);

        await Cast.Lina.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.ArtId, Name = "Art check", DeliverableKindId = artLink }, Ct);

        TeamPolicies policies = await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct);
        Assert.Equal((await LinkKindAsync(Cast.ArtId)).Id, Assert.Single(policies.ReviewTypes).DeliverableKindId);
    }

    [Fact]
    public async Task Two_leads_giving_up_a_kind_at_once_leave_the_team_one_of_its_own()
    {
        long artLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = artLink, Name = "Art page" }, Ct);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, artLink, Ct)));

        await using HasanaDbContext db = Cast.Workspace.Server.OpenDatabase();
        Assert.Equal(1, await db.DeliverableKinds.CountAsync(kind => kind.TeamId == Cast.ArtId && kind.IsBuiltIn && kind.Carries == DeliverableCarries.Link && !kind.IsReplaced, Ct));
    }

    [Fact]
    public async Task A_team_with_no_team_above_goes_back_to_Hasanas_own_kinds()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        long studioLink = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.Link);
        long studioPull = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.PullRequest);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.StudioId, Id = studioLink, Name = "Web page", LinkHost = "figma.com", Icon = DeliverableIcon.Design, IsOffered = false }, Ct);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.StudioId, Id = studioPull, Name = "Code", Icon = DeliverableIcon.Design, IsOffered = false }, Ct);

        await head.Teams.FollowUpperDeliverableKindAsync(Cast.StudioId, studioLink, Ct);
        await head.Teams.FollowUpperDeliverableKindAsync(Cast.StudioId, studioPull, Ct);

        TeamPolicies policies = await head.Teams.GetPoliciesAsync(Cast.StudioId, Ct);
        Assert.False(policies.HasTeamAbove);
        Assert.Equal(
            [(DeliverableCarries.Link, string.Empty, string.Empty, DeliverableIcon.Link, true, false), (DeliverableCarries.PullRequest, string.Empty, string.Empty, DeliverableIcon.PullRequest, false, false)],
            policies.DeliverableKinds.OrderBy(kind => kind.Carries).Select(kind => (kind.Carries, kind.Name, kind.LinkHost, kind.Icon, kind.IsOffered, kind.IsSetByTeam)));
        DeliverableKindView art = await LinkKindAsync(Cast.ArtId);
        Assert.Equal((Cast.ArtId, string.Empty, true), (art.TeamId, art.Name, art.IsOffered));
    }

    [Fact]
    public async Task Only_a_built_in_kind_of_the_team_itself_follows_the_team_above()
    {
        long figma = await DefineAsync(Form("Figma file"));
        long engineeringLink = await Cast.Workspace.KindIdAsync(Cast.EngineeringId, DeliverableCarries.Link);
        long untouched = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, figma, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, engineeringLink, Ct));
        await Cast.Lina.Teams.FollowUpperDeliverableKindAsync(Cast.ArtId, untouched, Ct);

        Assert.Equal(untouched, (await LinkKindAsync(Cast.ArtId)).Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_type_preselects_the_kind_that_counts_for_its_own_team_and_not_a_sibling_teams(bool isTurnedOff)
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        long design = await Cast.Workspace.CreateTeamAsync("Design", Cast.StudioId);
        long studioLink = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.Link);
        long artLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        long designLink = await Cast.Workspace.KindIdAsync(design, DeliverableCarries.Link);
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { PersonId = Cast.Mona.Id, TeamId = design, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        await Cast.Lina.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.ArtId, Name = "Art check", DeliverableKindId = artLink }, Ct);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.StudioId, Id = studioLink, Name = "Web page" }, Ct);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = design, Id = designLink, Name = "Design page" }, Ct);
        if (isTurnedOff)
            await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Id = artLink, IsOffered = false }, Ct);

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);

        Assert.Contains(designLink, options.Kinds.Select(kind => kind.Id));
        Assert.Equal(isTurnedOff ? null : studioLink, Assert.Single(options.Types).DeliverableKindId);
    }

    [Fact]
    public async Task A_type_of_a_team_whose_kind_a_team_below_shadows_preselects_the_lower_teams_kind()
    {
        TestWorkspace.Member head = await Cast.Workspace.AddPersonToAsync("Dana Omar", (Cast.StudioId, TeamRole.Lead));
        long studioLink = await Cast.Workspace.KindIdAsync(Cast.StudioId, DeliverableCarries.Link);
        long lowerLink = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            (await db.Teams.SingleAsync(team => team.Id == Cast.ArtId, Ct)).Name = "Web";
            db.TeamMemberships.Add(new TeamMembership { PersonId = Cast.Mona.Id, TeamId = Cast.StudioId, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        await head.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.StudioId, Name = "Studio check", DeliverableKindId = studioLink }, Ct);

        ReviewRequestOptions options = await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct);

        Assert.DoesNotContain(studioLink, options.Kinds.Select(kind => kind.Id));
        Assert.Equal(lowerLink, Assert.Single(options.Types).DeliverableKindId);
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
        long link = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);

        await AskAsync(Linked(figma, "https://embed.figma.com/design/xyz"));

        Assert.Equal("https://embed.figma.com/design/xyz", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        long another = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Another sketch");
        await AskAsync(another, Linked(link, "https://example.com/anything"));
    }

    [Fact]
    public async Task A_deliverable_carries_only_what_its_kind_carries()
    {
        long file = await DefineAsync(FileForm("Brand deck"));
        long pull = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.PullRequest);

        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(Linked(file, "https://example.com/deck")));
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => AskAsync(new DeliverableForm { Link = "https://example.com/deck", ReviewerIds = [Cast.Huda.Id] }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AskAsync(new DeliverableForm { KindId = pull, ReviewerIds = [Cast.Huda.Id] }));

        await AskAsync(new DeliverableForm { KindId = file, ReviewerIds = [Cast.Huda.Id] });

        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal((DeliverableCarries.File, string.Empty), (asked.Kind!.Carries, asked.Link));
    }

    [Fact]
    public async Task A_kind_that_is_off_or_belongs_to_another_team_is_not_offered_but_keeps_showing_on_what_was_asked()
    {
        DeliverableKindForm engineering = Form("Code review");
        engineering.TeamId = Cast.EngineeringId;
        await Cast.Rami.Teams.SaveDeliverableKindAsync(engineering, Ct);
        long foreign = (await Cast.Rami.Teams.GetPoliciesAsync(Cast.EngineeringId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Code review").Id;
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        DeliverableKindForm off = Form("Figma file");
        off.Id = figma;
        off.IsOffered = false;

        await Cast.Lina.Teams.SaveDeliverableKindAsync(off, Ct);

        Assert.DoesNotContain(figma, (await Cast.Mona.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Kinds.Select(kind => kind.Id));
        Assert.Equal(("Figma file", FIGMA), (Assert.Single((await DetailAsync()).Review!.Deliverables).Kind!.Name, Assert.Single((await DetailAsync()).Review!.Deliverables).Link));
        long another = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Another sketch");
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
        DeliverableForm change = new() { Id = id, Link = "https://www.figma.com/file/third", ReviewerIds = [Cast.Huda.Id] };
        await Cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [change] }, Ct);
        Assert.Equal("https://www.figma.com/file/third", Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
    }

    [Fact]
    public async Task A_changed_link_or_name_keeps_the_Approves_given_and_refuses_one_of_what_was_seen_before()
    {
        long figma = await DefineAsync(HostForm("Figma file", "figma.com"));
        DeliverableForm asked = Linked(figma, FIGMA);
        asked.ReviewerIds = [Cast.Huda.Id, Cast.Lina.Id];
        await AskAsync(asked);
        DeliverableView seen = Assert.Single((await DetailAsync()).Review!.Deliverables);
        VerdictForm approval = new() { TaskId = Cast.TaskId, DeliverableId = seen.Id, Round = 1, Revision = seen.Rounds[^1].Revision, Verdict = Verdict.Approve };
        await Cast.Huda.Reviews.GiveVerdictAsync(approval, Ct);

        foreach ((string name, string link) in new[] { (string.Empty, "https://www.figma.com/file/second"), ("Hero", "https://www.figma.com/file/second") })
        {
            DeliverableForm change = new() { Id = seen.Id, Name = name, Link = link, ReviewerIds = asked.ReviewerIds };
            await Cast.Mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [change] }, Ct);

            await TestWorkspace.AssertRefusedAsync(Refusal.ReviewedWorkChanged, () => Cast.Lina.Reviews.GiveVerdictAsync(approval, Ct));
            DeliverableView standing = Assert.Single((await DetailAsync()).Review!.Deliverables);
            Assert.Equal((1, false, false), (standing.Approvals, standing.Rounds[^1].Verdicts[0].IsStale, standing.Reviewers.Any(reviewer => reviewer.IsApprovedBeforeChange)));
            approval.Revision = standing.Rounds[^1].Revision;
        }

        await Cast.Lina.Reviews.GiveVerdictAsync(approval, Ct);
        Assert.Equal(ReviewOutcome.Approved, Assert.Single((await DetailAsync()).Review!.Deliverables).Outcome);
    }

    [Fact]
    public async Task A_next_round_keeps_the_link_when_none_is_sent_and_takes_none_for_a_deliverable_without_one()
    {
        long figma = await DefineAsync(Form("Figma file"));
        await AskAsync(Linked(figma, FIGMA));
        await SendBackAsync();
        long id = Assert.Single((await DetailAsync()).Review!.Deliverables).Id;

        await Cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = id }, Ct);

        Assert.Equal(FIGMA, Assert.Single((await DetailAsync()).Review!.Deliverables).Link);
        long another = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Another sketch");
        await AskAsync(another, new DeliverableForm { ReviewerIds = [Cast.Huda.Id] });
        await SendBackAsync(another);
        long plain = Assert.Single((await DetailAsync(another)).Review!.Deliverables).Id;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther,
            () => Cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = another, DeliverableId = plain, Link = "https://example.com/x" }, Ct));
    }

    [Fact]
    public async Task A_Review_type_preselects_a_kind_of_its_team_and_a_pull_request_only_while_the_team_offers_it()
    {
        long figma = await DefineAsync(Form("Figma file"));
        long pull = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.PullRequest);
        ReviewTypeForm type = new() { TeamId = Cast.ArtId, Name = "Art check", DeliverableKindId = pull };
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Cast.Lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = long.MaxValue;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => Cast.Lina.Teams.SaveReviewTypeAsync(type, Ct));
        type.DeliverableKindId = figma;
        await Cast.Lina.Teams.SaveReviewTypeAsync(type, Ct);
        await Cast.Workspace.TurnOnPullRequestKindAsync(Cast.ArtId);
        await Cast.Lina.Teams.SaveReviewTypeAsync(new ReviewTypeForm { TeamId = Cast.ArtId, Name = "Code review", DeliverableKindId = pull }, Ct);
        await Cast.Lina.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        await Cast.Mona.HandOffAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);

        IReadOnlyList<OfferedReviewType> types = (await Cast.Omar.Reviews.GetRequestOptionsAsync(Cast.TaskId, Ct)).Types;
        OfferedReviewType offered = types.Single(candidate => candidate.Name == "Art check");

        Assert.Equal(figma, offered.DeliverableKindId);
        Assert.Null(types.Single(candidate => candidate.Name == "Code review").DeliverableKindId);
        await Cast.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = Cast.TaskId,
            Deliverables = [new DeliverableForm { TypeId = offered.Id, KindId = figma, Link = FIGMA, ReviewerIds = [Cast.Mona.Id] }],
        }, Ct);
        DeliverableView asked = Assert.Single((await DetailAsync()).Review!.Deliverables);
        Assert.Equal(("Art check", figma, FIGMA), (asked.Name, asked.Kind!.Id, asked.Link));
    }

    private static DeliverableForm Linked(long kindId, string link) => new() { KindId = kindId, Link = link, ReviewerIds = [] };

    private DeliverableKindForm Form(string name) => new() { TeamId = Cast.ArtId, Name = name };

    private DeliverableKindForm HostForm(string name, string host) => new() { TeamId = Cast.ArtId, Name = name, LinkHost = host };

    private DeliverableKindForm FileForm(string name) => new() { TeamId = Cast.ArtId, Name = name, Carries = DeliverableCarries.File };

    private static (string Name, bool IsOffered) Pair(TeamPolicies policies, long kindId)
    {
        DeliverableKindView kind = policies.DeliverableKinds.Single(candidate => candidate.Id == kindId);
        return (kind.Name, kind.IsOffered);
    }

    private static DeliverableKindView KindNamed(TeamPolicies policies, string name) => Assert.Single(policies.DeliverableKinds, kind => kind.Name == name);

    /// <summary>The one built-in link kind that counts for the team with <paramref name="teamId" />.</summary>
    private async Task<DeliverableKindView> LinkKindAsync(long teamId) =>
        Assert.Single((await Cast.Lina.Teams.GetPoliciesAsync(teamId, Ct)).DeliverableKinds, kind => kind is { IsBuiltIn: true, Carries: DeliverableCarries.Link });

    private async Task<long> DefineAsync(DeliverableKindForm form)
    {
        await Cast.Lina.Teams.SaveDeliverableKindAsync(form, Ct);
        return KindNamed(await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct), form.Name).Id;
    }

    private Task AskAsync(DeliverableForm deliverable) => AskAsync(Cast.TaskId, deliverable);

    /// <summary>Mona asks Huda, unless <paramref name="deliverable" /> names its reviewers, to approve task <paramref name="taskId" /> for it.</summary>
    private Task AskAsync(long taskId, DeliverableForm deliverable)
    {
        if (deliverable.ReviewerIds.Count == 0)
            deliverable.ReviewerIds = [Cast.Huda.Id];

        return Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [deliverable] }, Ct);
    }

    private Task ResubmitAsync(long deliverableId, string link) =>
        Cast.Mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = Cast.TaskId, DeliverableId = deliverableId, Link = link }, Ct);

    private Task SendBackAsync() => SendBackAsync(Cast.TaskId);

    private async Task SendBackAsync(long taskId)
    {
        DeliverableView deliverable = Assert.Single((await DetailAsync(taskId)).Review!.Deliverables);
        await Cast.Huda.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = taskId,
            DeliverableId = deliverable.Id,
            Round = deliverable.Rounds.Count,
            Verdict = Verdict.RequestChanges,
            Comment = "Redo the sky",
        }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => DetailAsync(Cast.TaskId);

    private Task<TaskDetail> DetailAsync(long taskId) => Cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
}

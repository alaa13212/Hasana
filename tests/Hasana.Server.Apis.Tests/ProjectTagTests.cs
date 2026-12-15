using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectTagTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _suffix = $"-{postgres.NextUniqueId()}";
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private long _art;
    private long _spring;
    private long _tools;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Member));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
        _tools = await _lina.CreateProjectAsync("Tools", engineering);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_tag_is_renamed_and_recoloured_by_whoever_may_change_any_project_that_lists_it_and_the_change_shows_in_each()
    {
        string typo = Tag("Urgnt");
        string urgent = Tag("Urgent");
        await CreateAsync(_mona, (_spring, typo));
        await CreateAsync(_lina, (_tools, typo.ToLowerInvariant()));
        long tag = Assert.Single(await TagsOf(_mona, _spring)).Id;

        await _lina.Tags.EditTagAsync(new EditTagForm { TagId = tag, Name = $" {urgent} ", Colour = TagColour.Purple }, Ct);

        Assert.Equal((tag, urgent, TagColour.Purple), Only(await TagsOf(_mona, _spring)));
        Assert.Equal((tag, urgent, TagColour.Purple), Only(await TagsOf(_mona, _tools)));
        await _mona.Tags.EditTagAsync(new EditTagForm { TagId = tag, Name = urgent.ToUpperInvariant(), Colour = TagColour.Purple }, Ct);
        Assert.Equal(urgent.ToUpperInvariant(), Assert.Single(await TagsOf(_lina, _tools)).Name);
    }

    [Fact]
    public async Task Two_tags_cannot_share_a_name_ignoring_case()
    {
        string urgent = Tag("Urgent");
        string art = Tag("Art");
        await CreateAsync(_mona, (_spring, urgent));
        await CreateAsync(_mona, (_spring, art));
        await CreateAsync(_mona, (_spring, urgent.ToLowerInvariant()));
        ProjectTagView[] tags = (await TagsOf(_mona, _spring)).ToArray();

        Assert.Equal([art, urgent], tags.Select(tag => tag.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateTagName,
            () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = tags[0].Id, Name = $" {urgent.ToUpperInvariant()} ", Colour = TagColour.Red }, Ct));
    }

    [Fact]
    public async Task Two_renames_at_once_to_one_name_refuse_one()
    {
        for (int round = 0; round < 10; round++)
        {
            string first = Tag($"First {round}");
            string second = Tag($"Second {round}");
            string same = Tag($"Same {round}");
            await CreateAsync(_mona, (_spring, first));
            await CreateAsync(_mona, (_spring, second));
            ProjectTagView[] tags = (await TagsOf(_mona, _spring)).Where(tag => tag.Name == first || tag.Name == second).ToArray();
            Task[] renames = tags.Select(tag => _mona.Tags.EditTagAsync(new EditTagForm { TagId = tag.Id, Name = same }, Ct)).ToArray();

            await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateTagName, () => Task.WhenAll(renames));

            Assert.Equal(1, renames.Count(rename => rename.IsCompletedSuccessfully));
        }
    }

    [Fact]
    public async Task A_list_names_the_other_projects_of_a_tag_that_the_reader_can_read_and_says_when_there_are_others()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ProjectVisibility.Private));
        string urgent = Tag("Urgent");
        await CreateAsync(_mona, (_spring, urgent));

        ProjectTagView alone = Assert.Single(await TagsOf(_lina, _spring));
        await CreateAsync(_lina, (_tools, urgent));
        await CreateAsync(_mona, (secret, urgent));

        Assert.Empty(alone.OtherProjectNames);
        Assert.False(alone.IsInUnreadableProjects);
        ProjectTagView asMona = Assert.Single(await TagsOf(_mona, _spring));
        Assert.Equal(["Secret sequel", "Tools"], asMona.OtherProjectNames);
        Assert.False(asMona.IsInUnreadableProjects);
        ProjectTagView asLina = Assert.Single(await TagsOf(_lina, _tools));
        Assert.Equal(["Spring release"], asLina.OtherProjectNames);
        Assert.True(asLina.IsInUnreadableProjects);
    }

    [Fact]
    public async Task A_deleted_project_that_lists_a_tag_is_not_reported_as_one_the_reader_cannot_read_and_is_named_again_once_restored()
    {
        long gone = await _mona.CreateProjectAsync("Gone", (_art, ProjectVisibility.Public));
        string urgent = Tag("Urgent");
        await CreateAsync(_lina, (_tools, urgent));
        await CreateAsync(_mona, (gone, urgent));
        TestWorkspace.Member admin = await _workspace.AddAdminAsync("Amal Admin");
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(admin.Browser);
        Assert.Equal(["Gone"], Assert.Single(await TagsOf(_lina, _tools)).OtherProjectNames);

        await deletion.DeleteProjectAsync(gone, Ct);

        ProjectTagView whileDeleted = Assert.Single(await TagsOf(_lina, _tools));
        Assert.Empty(whileDeleted.OtherProjectNames);
        Assert.False(whileDeleted.IsInUnreadableProjects);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = gone }, Ct);
        ProjectTagView restored = Assert.Single(await TagsOf(_lina, _tools));
        Assert.Equal(["Gone"], restored.OtherProjectNames);
        Assert.False(restored.IsInUnreadableProjects);
    }

    [Fact]
    public async Task Only_whoever_may_change_the_project_adds_and_takes_off_its_tags_and_only_a_listing_project_s_changer_edits_one()
    {
        string urgentName = Tag("Urgent");
        await CreateAsync(_mona, (_spring, urgentName));
        long urgent = Assert.Single(await TagsOf(_mona, _spring)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => CreateAsync(_lina, (_spring, Tag("Mine"))));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _lina.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = _spring, TagId = urgent }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _lina.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = Tag("Mine") }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => CreateAsync(_mona, (_spring, " ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTagColour,
            () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = urgentName, Colour = (TagColour)99 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = TestWorkspace.UNKNOWN_ID, Name = Tag("Mine") }, Ct));
    }

    [Fact]
    public async Task A_tag_listed_only_in_projects_the_caller_cannot_read_is_answered_as_unknown()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ProjectVisibility.Private));
        await CreateAsync(_mona, (secret, Tag("Falcon")));
        long falcon = Assert.Single(await TagsOf(_mona, secret)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _lina.Tags.EditTagAsync(new EditTagForm { TagId = falcon, Name = Tag("Hawk") }, Ct));
    }

    private string Tag(string name) => $"{name}{_suffix}";

    private static Task CreateAsync(TestWorkspace.Member member, (long ProjectId, string Name) tag) =>
        member.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = tag.ProjectId, Name = tag.Name }, Ct);

    private static Task<IReadOnlyList<ProjectTagView>> TagsOf(TestWorkspace.Member member, long projectId) =>
        member.Tags.GetProjectTagsAsync(projectId, Ct);

    private static (long Id, string Name, TagColour Colour) Only(IReadOnlyList<ProjectTagView> tags)
    {
        ProjectTagView tag = Assert.Single(tags);
        return (tag.Id, tag.Name, tag.Colour);
    }
}

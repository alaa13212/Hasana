using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectTagTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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
        await CreateAsync(_mona, (_spring, "Urgnt"));
        await CreateAsync(_lina, (_tools, "urgnt"));
        long tag = Assert.Single(await TagsOf(_mona, _spring)).Id;

        await _lina.Tags.EditTagAsync(new EditTagForm { TagId = tag, Name = " Urgent ", Colour = TagColour.Purple }, Ct);

        Assert.Equal((tag, "Urgent", TagColour.Purple), Only(await TagsOf(_mona, _spring)));
        Assert.Equal((tag, "Urgent", TagColour.Purple), Only(await TagsOf(_mona, _tools)));
        await _mona.Tags.EditTagAsync(new EditTagForm { TagId = tag, Name = "URGENT", Colour = TagColour.Purple }, Ct);
        Assert.Equal("URGENT", Assert.Single(await TagsOf(_lina, _tools)).Name);
    }

    [Fact]
    public async Task Two_tags_cannot_share_a_name_ignoring_case()
    {
        await CreateAsync(_mona, (_spring, "Urgent"));
        await CreateAsync(_mona, (_spring, "Art"));
        await CreateAsync(_mona, (_spring, "urgent"));
        ProjectTagView[] tags = (await TagsOf(_mona, _spring)).ToArray();

        Assert.Equal(["Art", "Urgent"], tags.Select(tag => tag.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateTagName,
            () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = tags[0].Id, Name = " URGENT ", Colour = TagColour.Red }, Ct));
    }

    [Fact]
    public async Task Two_renames_at_once_to_one_name_refuse_one()
    {
        for (int round = 0; round < 10; round++)
        {
            await CreateAsync(_mona, (_spring, $"First {round}"));
            await CreateAsync(_mona, (_spring, $"Second {round}"));
            ProjectTagView[] tags = (await TagsOf(_mona, _spring)).Where(tag => tag.Name.EndsWith($" {round}", StringComparison.Ordinal)).ToArray();
            Task[] renames = tags.Select(tag => _mona.Tags.EditTagAsync(new EditTagForm { TagId = tag.Id, Name = $"Same {round}" }, Ct)).ToArray();

            await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateTagName, () => Task.WhenAll(renames));

            Assert.Equal(1, renames.Count(rename => rename.IsCompletedSuccessfully));
        }
    }

    [Fact]
    public async Task A_list_names_the_other_projects_of_a_tag_that_the_reader_can_read_and_says_when_there_are_others()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ProjectVisibility.Private));
        await CreateAsync(_mona, (_spring, "Urgent"));

        ProjectTagView alone = Assert.Single(await TagsOf(_lina, _spring));
        await CreateAsync(_lina, (_tools, "Urgent"));
        await CreateAsync(_mona, (secret, "Urgent"));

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
    public async Task Only_whoever_may_change_the_project_adds_and_takes_off_its_tags_and_only_a_listing_project_s_changer_edits_one()
    {
        await CreateAsync(_mona, (_spring, "Urgent"));
        long urgent = Assert.Single(await TagsOf(_mona, _spring)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => CreateAsync(_lina, (_spring, "Mine")));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _lina.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = _spring, TagId = urgent }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => _lina.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => CreateAsync(_mona, (_spring, " ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTagColour,
            () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = "Urgent", Colour = (TagColour)99 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent + 100, Name = "Mine" }, Ct));
    }

    [Fact]
    public async Task A_tag_listed_only_in_projects_the_caller_cannot_read_is_answered_as_unknown()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ProjectVisibility.Private));
        await CreateAsync(_mona, (secret, "Falcon"));
        long falcon = Assert.Single(await TagsOf(_mona, secret)).Id;

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => TagsOf(_lina, secret));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => CreateAsync(_lina, (secret, "Falcon")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject,
            () => _lina.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = secret, TagId = falcon }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _lina.Tags.EditTagAsync(new EditTagForm { TagId = falcon, Name = "Mine" }, Ct));
    }

    private static (long, string, TagColour) Only(IReadOnlyList<ProjectTagView> tags)
    {
        ProjectTagView tag = Assert.Single(tags);
        return (tag.Id, tag.Name, tag.Colour);
    }

    private static Task CreateAsync(TestWorkspace.Member member, (long ProjectId, string Name) tag) =>
        member.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = tag.ProjectId, Name = tag.Name }, Ct);

    private static Task<IReadOnlyList<ProjectTagView>> TagsOf(TestWorkspace.Member member, long projectId) => member.Tags.GetProjectTagsAsync(projectId, Ct);
}

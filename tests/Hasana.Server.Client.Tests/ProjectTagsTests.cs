using AngleSharp.Dom;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectTagsTests : LocalisedContextBase
{
    private readonly List<ProjectTagView> _tags =
    [
        new ProjectTagView(1, "Urgent", TagColour.Red, [], false),
        new ProjectTagView(2, "Theme", TagColour.Blue, ["Ideas", "Quiet"], false),
        new ProjectTagView(3, "Release", TagColour.Green, ["Tools"], true),
        new ProjectTagView(4, "Art", TagColour.Cyan, [], true),
    ];

    private readonly StubChangeFeed _changes = new();

    public ProjectTagsTests()
    {
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), _tags);
    }

    [Theory]
    [InlineData("en", "Tags", "New tag", "Take \u2068Urgent\u2069 off the list", "Edit \u2068Urgent\u2069", "Purple")]
    [InlineData("ar", "الوسوم", "وسم جديد", "إزالة \u2068Urgent\u2069 من القائمة", "تعديل \u2068Urgent\u2069", "بنفسجي")]
    public void The_list_speaks_its_language_shows_each_tag_in_its_colour_and_fits_a_phone(string code, string heading, string create, string takeOff, string edit, string purple)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTags> list = Show();

        Assert.Equal(heading, list.Find("#project-tags-section h2").TextContent);
        Assert.Equal(create, list.Find("#new-project-tag-open").TextContent.Trim());
        Assert.Equal(takeOff, list.Find("#unlist-tag-1").GetAttribute("aria-label"));
        Assert.Equal(edit, list.Find("#edit-tag-1-open").GetAttribute("aria-label"));
        Assert.Contains(purple, list.Find("#edit-tag-1-colour").TextContent);
        Assert.Equal(["Urgent", "Theme", "Release", "Art"], list.FindAll("#project-tags > li > span .tag-chip").Select(chip => chip.TextContent.Trim()));
        Assert.Equal(((int)TagColour.Red).ToString(), list.Find("#project-tags .tag-chip").GetAttribute("data-tone"));
        AssertFitsAPhone(list);
    }

    [Theory]
    [InlineData("en", "Also used by Ideas, Quiet. Changes show there too.", "Also used by Tools and other projects. Changes show there too.",
        "Also used by other projects. Changes show there too.")]
    [InlineData("ar", "يُستخدم أيضًا في Ideas، Quiet. تظهر التغييرات هناك كذلك.", "يُستخدم أيضًا في Tools وفي مشاريع أخرى. تظهر التغييرات هناك كذلك.",
        "يُستخدم أيضًا في مشاريع أخرى. تظهر التغييرات هناك كذلك.")]
    public void Editing_a_tag_says_when_other_projects_use_it(string code, string named, string namedAndOthers, string others)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTags> list = Show();

        Assert.Empty(list.FindAll("#edit-tag-1-shared"));
        Assert.Equal(named, list.Find("#edit-tag-2-shared").TextContent.Trim());
        Assert.Equal(namedAndOthers, list.Find("#edit-tag-3-shared").TextContent.Trim());
        Assert.Equal(others, list.Find("#edit-tag-4-shared").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Only people who work on Art's projects can change this.")]
    [InlineData("ar", "يستطيع تغيير هذا العاملون على مشاريع Art فقط.")]
    public void Someone_who_may_not_change_the_tags_reads_them_and_is_told_who_may(string code, string note)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectTags> list = Show(canEdit: false);

        Assert.Equal(note, list.Find("#project-tags-note").TextContent);
        Assert.NotEmpty(list.FindAll("#project-tags li"));
        Assert.Empty(list.FindAll("#new-project-tag-open, [id^=edit-tag-], [id^=unlist-tag-]"));
    }

    [Fact]
    public void A_tag_is_added_renamed_recoloured_and_taken_off_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectTags> list = Show();

        list.Find("#new-project-tag-name").Change("Villain");
        list.Find("#new-project-tag-form").Submit();
        list.Find("#edit-tag-1-name").Change("Now");
        list.Find("#edit-tag-1-colour").Change(((int)TagColour.Purple).ToString());
        list.Find("#edit-tag-1-form").Submit();
        list.Find("#unlist-tag-2").Click();

        NewProjectTagForm created = Assert.Single(Server.Sent<ITagService, NewProjectTagForm>(service => service.CreateTagAsync(default!, default)));
        Assert.Equal((5L, "Villain"), (created.ProjectId, created.Name));
        EditTagForm edited = Assert.Single(Server.Sent<ITagService, EditTagForm>(service => service.EditTagAsync(default!, default)));
        Assert.Equal((1L, "Now", TagColour.Purple), (edited.TagId, edited.Name, edited.Colour));
        ProjectTagForm unlisted = Assert.Single(Server.Sent<ITagService, ProjectTagForm>(service => service.RemoveProjectTagAsync(default!, default)));
        Assert.Equal((5L, 2L), (unlisted.ProjectId, unlisted.TagId));
    }

    [Fact]
    public void A_new_tag_stands_in_the_list_before_the_server_answers_and_its_words_return_when_it_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> creating = Server.Hold<ITagService>(service => service.CreateTagAsync(default!, default));
        IRenderedComponent<ProjectTags> list = Show();

        list.Find("#new-project-tag-name").Change("Villain");
        list.Find("#new-project-tag-form").Submit();

        list.WaitForAssertion(() => Assert.Equal(5, list.FindAll("#project-tags > li").Count));
        Assert.Equal(string.Empty, list.Find("#new-project-tag-name").GetAttribute("value") ?? string.Empty);
        creating.SetException(new RefusedException(Refusal.DuplicateTagName));
        list.WaitForAssertion(() => Assert.Equal("Villain", list.Find("#new-project-tag-name").GetAttribute("value")));
        Assert.Equal(4, list.FindAll("#project-tags > li").Count);
        Assert.NotEmpty(list.FindAll("#new-project-tag [role=alert]"));
    }

    [Fact]
    public void What_the_server_refuses_is_shown()
    {
        UseLanguage("en");
        Server.Refuse<ITagService>(service => service.EditTagAsync(default!, default), Refusal.DuplicateTagName);
        Server.Refuse<ITagService>(service => service.RemoveProjectTagAsync(default!, default), Refusal.DuplicateTagName);
        IRenderedComponent<ProjectTags> list = Show();

        list.Find("#edit-tag-1-name").Change("Theme");
        list.Find("#edit-tag-1-form").Submit();

        Assert.Equal("Another tag already has this name.", list.Find("#edit-tag-1-form [role=alert]").TextContent.Trim());

        list.Find("#unlist-tag-1").Click();

        IElement sectionAlert = Assert.Single(list.FindAll("#project-tags-section [role=alert]"), alert => alert.Closest("form") is null);
        Assert.Contains("Another tag already has this name.", sectionAlert.TextContent);
    }

    [Fact]
    public async Task A_change_by_someone_else_reloads_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectTags> list = Show();
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default),
            [.. _tags, new ProjectTagView(8, "Villain", TagColour.Teal, [], false)]);

        await list.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.ProjectTags, 5)));

        Assert.Contains("Villain", list.Find("#project-tags").TextContent);
    }

    private IRenderedComponent<ProjectTags> Show(bool canEdit = true) =>
        Render<ProjectTags>(parameters => parameters.Add(tags => tags.ProjectId, 5).Add(tags => tags.Settings, DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", CanEdit = canEdit }));
}

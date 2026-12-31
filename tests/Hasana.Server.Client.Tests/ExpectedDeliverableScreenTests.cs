using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ExpectedDeliverableScreenTests : LocalisedContextBase
{
    private const long TASK = 1;
    private const long FIGMA = 31;
    private const long FILE = 32;

    private static readonly PersonSummary HUDA = new(7, "Huda", "huda@example.com");
    private static readonly PersonSummary OMAR = new(8, "Omar", "omar@example.com");
    private static readonly TeamSummary BRAND = new(5, "Brand", null, TeamRights.NONE);

    private static readonly ExpectedDeliverablesView LISTED = new(
    [
        new ExpectedDeliverableView(11, "Hero layout", "Desktop and phone", new DeliverableKindSummary(FIGMA, "Figma file", DeliverableCarries.Link, DeliverableIcon.Design), HUDA, null),
        new ExpectedDeliverableView(12, string.Empty, "Print size", new DeliverableKindSummary(FILE, string.Empty, DeliverableCarries.File, DeliverableIcon.File), null, null),
        new ExpectedDeliverableView(13, "Release notes", string.Empty, null, null, BRAND),
    ], CanChange: true);

    private readonly StubChangeFeed _changes = new();

    public ExpectedDeliverableScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IExpectedDeliverableService>(service => service.SaveAsync(default!, default));
        Server.Answer<IExpectedDeliverableService>(service => service.RemoveAsync(default!, default));
        Server.Answer<IExpectedDeliverableService, ExpectedDeliverableOptions>(service => service.GetOptionsAsync(default, default), new ExpectedDeliverableOptions(
        [
            new DeliverableKindView(FIGMA, 5, "Brand", "Figma file", DeliverableCarries.Link, "figma.com", DeliverableIcon.Design, IsOffered: true, IsBuiltIn: false),
            new DeliverableKindView(FILE, 5, "Brand", string.Empty, DeliverableCarries.File, string.Empty, DeliverableIcon.File, IsOffered: true, IsBuiltIn: true),
        ], [HUDA, OMAR], [BRAND]));
    }

    [Theory]
    [InlineData("en", "Deliverables", "0 of 3 delivered", "Still to deliver", "File", "Huda approves it")]
    [InlineData("ar", "المُخرَجات", "سُلِّم 0 من 3", "لم يُسلَّم بعد", "ملف", "بموافقة Huda")]
    public void The_task_pane_lists_what_is_expected_with_the_count_the_kind_the_note_and_the_approver(string code, string heading, string progress, string group, string file, string approves)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);

        Assert.Contains(heading, pane.Find("#task-expected h3").TextContent);
        Assert.Equal(progress, pane.Find("#expected-progress").TextContent);
        Assert.Equal(group, pane.Find("#task-expected h4").TextContent);
        Assert.Equal(["Hero layout", file, "Release notes"], pane.FindAll(".expected-name").Select(name => name.TextContent));
        Assert.Equal(["Figma file · Desktop and phone", "Print size"], pane.FindAll(".expected-detail").Select(detail => detail.TextContent));
        IReadOnlyList<IElement> lines = pane.FindAll(".expected-line");
        Assert.Contains(approves, lines[0].TextContent);
        Assert.Equal(file, lines[1].TextContent.Trim());
        Assert.Contains("Brand", lines[2].TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_reader_who_may_not_change_the_list_sees_it_without_buttons()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED with { CanChange = false });

        Assert.Equal(3, pane.FindAll(".expected-item").Count);
        Assert.Empty(pane.FindAll("#task-expected button, #add-expected-open"));
    }

    [Theory]
    [InlineData("en", "Expected deliverable")]
    [InlineData("ar", "مُخرَج مطلوب")]
    public async Task A_task_with_no_list_offers_only_the_choice_that_opens_the_form_to_whoever_may_add_one(string code, string choice)
    {
        UseLanguage(code);
        Assert.Empty(OpenPane(ExpectedDeliverablesView.NONE).FindAll("#task-expected, #add-expected-open"));

        IRenderedComponent<TaskPane> pane = OpenPane(ExpectedDeliverablesView.NONE with { CanChange = true });
        Assert.Empty(pane.FindAll("#task-expected"));
        Assert.Equal(choice, pane.Find("#task-addable #add-expected-open").TextContent.Trim());

        await pane.Find("#add-expected-open").ClickAsync();

        Assert.NotNull(await pane.WaitForElementAsync("#add-expected-name"));
    }

    [Theory]
    [InlineData("en", "Something else", "Name", "Name (optional)", "Nobody, handing it over is enough", "Huda (you)")]
    [InlineData("ar", "شيء آخر", "الاسم", "الاسم (اختياري)", "لا أحد، يكفي تسليمه", "Huda (أنت)")]
    public async Task A_picked_kind_makes_the_name_optional_and_gives_its_own(string code, string somethingElse, string name, string nameOptional, string nobody, string me)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await OpenAddingAsync();

        Assert.Equal(somethingElse, pane.FindAll("#add-expected-kind label")[^1].TextContent.Trim());
        Assert.Equal(3, pane.FindAll("#add-expected-kind label svg").Count);
        Assert.Equal([nobody, me], pane.FindAll("#add-expected-approver label .truncate").Select(label => Plain(label.TextContent)));
        Assert.True(pane.Find("#add-expected-approver-none").HasAttribute("checked"));
        Assert.Equal(name, pane.Find("label[for=add-expected-name]").TextContent.Trim());

        await pane.Find($"#add-expected-kind-{FIGMA}").ChangeAsync(true);

        Assert.Equal(nameOptional, pane.Find("label[for=add-expected-name]").TextContent.Trim());
        Assert.Equal("Figma file", pane.Find("#add-expected-name").GetAttribute("placeholder"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Give it a name, or pick what kind it is.")]
    [InlineData("ar", "أعطه اسمًا أو اختر نوعه.")]
    public async Task Something_with_no_kind_is_not_sent_without_a_name(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await OpenAddingAsync();

        await pane.Find("#add-expected-form").SubmitAsync();

        Assert.Equal(refused, pane.Find("#add-expected-name-refusal").TextContent.Trim());
        Assert.Empty(Saved());
    }

    [Fact]
    public async Task Adding_sends_the_kind_the_note_and_the_approver_and_empties_the_form()
    {
        IRenderedComponent<TaskPane> pane = await OpenAddingAsync();
        await pane.Find($"#add-expected-kind-{FIGMA}").ChangeAsync(true);
        await pane.Find("#add-expected-note").ChangeAsync("Desktop and phone");
        await pane.Find("#add-expected-approver-me").ChangeAsync(true);

        await pane.Find("#add-expected-form").SubmitAsync();

        ExpectedDeliverableForm sent = Assert.Single(Saved());
        Assert.Equal((TASK, null, FIGMA, "", "Desktop and phone", HUDA.Id, null), (sent.TaskId, sent.Id, sent.KindId, sent.Name, sent.Note, sent.ApproverId, sent.ApproverTeamId));
        await pane.WaitForAssertionAsync(() => Assert.Empty(pane.FindAll("#add-expected-form")));
        await pane.Find("#add-expected-open").ClickAsync();
        Assert.Empty((await pane.WaitForElementAsync("#add-expected-note")).TextContent);
    }

    [Fact]
    public async Task Someone_else_or_a_team_can_be_picked_to_approve_it()
    {
        IRenderedComponent<TaskPane> pane = await OpenAddingAsync();
        await pane.Find("#add-expected-name").ChangeAsync("Release notes");

        pane.Pick("add-expected-other", 1);
        Assert.Contains("Brand", pane.Find("#add-expected-other").TextContent);
        Assert.False(pane.Find("#add-expected-approver-none").HasAttribute("checked"));
        await pane.Find("#add-expected-form").SubmitAsync();

        ExpectedDeliverableForm sent = Assert.Single(Saved());
        Assert.Equal((null, (long?)BRAND.Id), (sent.ApproverId, sent.ApproverTeamId));
    }

    [Fact]
    public async Task A_refused_form_stays_open_with_its_words()
    {
        UseLanguage("en");
        Server.Refuse<IExpectedDeliverableService>(service => service.SaveAsync(default!, default), Refusal.ExpectedDeliverableLimitReached);
        IRenderedComponent<TaskPane> pane = await OpenAddingAsync();
        await pane.Find("#add-expected-name").ChangeAsync("Release notes");

        await pane.Find("#add-expected-form").SubmitAsync();

        await pane.WaitForAssertionAsync(() => Assert.Contains("at most 20", pane.Find("#add-expected").TextContent));
        Assert.Equal("Release notes", pane.Find("#add-expected-name").GetAttribute("value"));
        Assert.Equal(3, pane.FindAll(".expected-item").Count);
    }

    [Theory]
    [InlineData("en", "Change Hero layout", "Remove Hero layout")]
    [InlineData("ar", "تعديل Hero layout", "إزالة Hero layout")]
    public async Task An_item_is_changed_in_its_place_and_removed_with_buttons_that_name_it(string code, string change, string remove)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        Assert.Equal(change, Plain(pane.Find("#change-expected-11-open").TextContent));
        Assert.Equal(remove, Plain(pane.Find("#remove-expected-11").GetAttribute("aria-label")!));

        await pane.Find("#change-expected-11-open").ClickAsync();
        IElement name = await pane.WaitForElementAsync("#change-expected-11-name");
        Assert.Equal("Hero layout", name.GetAttribute("value"));
        Assert.Empty(pane.FindAll("#remove-expected-11"));
        await name.ChangeAsync("Hero page");
        await pane.Find("#change-expected-11-form").SubmitAsync();

        ExpectedDeliverableForm sent = Assert.Single(Saved());
        Assert.Equal((TASK, 11L, FIGMA, "Hero page", HUDA.Id), (sent.TaskId, sent.Id, sent.KindId, sent.Name, sent.ApproverId));

        await pane.Find("#remove-expected-12").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Equal(new RemoveExpectedDeliverableForm(TASK, 12), Assert.Single(Server.Sent<IExpectedDeliverableService, RemoveExpectedDeliverableForm>(service => service.RemoveAsync(default!, default)))));
    }

    [Fact]
    public async Task Words_being_typed_stay_when_somebody_else_changes_the_list()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        await pane.Find("#change-expected-11-open").ClickAsync();
        await (await pane.WaitForElementAsync("#change-expected-11-name")).ChangeAsync("Hero page");
        await pane.Find("#add-expected-open").ClickAsync();
        await (await pane.WaitForElementAsync("#add-expected-name")).ChangeAsync("Icons");

        Answer(LISTED with { Items = [LISTED.Items[0] with { Note = "Phone only" }] });
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        await pane.WaitForAssertionAsync(() => Assert.Equal("Figma file · Phone only", Assert.Single(pane.FindAll(".expected-detail")).TextContent));
        Assert.Equal("Hero page", pane.Find("#change-expected-11-name").GetAttribute("value"));
        Assert.Equal("Icons", pane.Find("#add-expected-name").GetAttribute("value"));
    }

    [Fact]
    public void An_Intake_item_shows_its_list_with_the_buttons_of_whoever_triages_it()
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Triage = new TriageRights(CanTriage: true, CanClaim: false), Expected = LISTED });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.WaitForAssertion(() => Assert.Equal(3, pane.FindAll(".expected-item").Count));
        Assert.Single(pane.FindAll("#add-expected-open"));
    }

    [Theory]
    [InlineData("en", ActivityKind.ExpectedDeliverableAdded, null, "Hero layout", "added “Hero layout” to the expected deliverables")]
    [InlineData("ar", ActivityKind.ExpectedDeliverableAdded, null, "Hero layout", "أضاف «Hero layout» إلى المُخرَجات المطلوبة")]
    [InlineData("en", ActivityKind.ExpectedDeliverableChanged, "File", null, "changed “File” in the expected deliverables")]
    [InlineData("ar", ActivityKind.ExpectedDeliverableChanged, "File", null, "عدّل «ملف» في المُخرَجات المطلوبة")]
    [InlineData("en", ActivityKind.ExpectedDeliverableRemoved, null, null, "removed “Expected deliverable” from the expected deliverables")]
    [InlineData("ar", ActivityKind.ExpectedDeliverableRemoved, null, null, "أزال «مُخرَج مطلوب» من المُخرَجات المطلوبة")]
    public void The_activity_sentence_names_what_changed(string code, ActivityKind kind, string? carries, string? name, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(component => component.Entry, new ActivityView(OMAR.AsActor(), default, kind, carries, name, null)));

        Assert.Contains(words, string.Concat(sentence.Nodes.Select(node => node.TextContent)));
    }

    private async Task<IRenderedComponent<TaskPane>> OpenAddingAsync()
    {
        IRenderedComponent<TaskPane> pane = OpenPane(LISTED);
        await pane.Find("#add-expected-open").ClickAsync();
        await pane.WaitForElementAsync($"#add-expected-kind-{FIGMA}");
        return pane;
    }

    private IRenderedComponent<TaskPane> OpenPane(ExpectedDeliverablesView expected)
    {
        Answer(expected);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters
            .Add(component => component.TaskId, TASK)
            .AddCascadingValue(new SignedInPerson(HUDA.Id, HUDA.Name, IsWorkspaceAdmin: false, HasLetterShortcuts: false)));
        pane.WaitForElement(".task-properties");
        return WaitUntilEditable(pane);
    }

    private void Answer(ExpectedDeliverablesView expected) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.BARE_TASK_DETAIL with { Expected = expected });

    private IReadOnlyList<ExpectedDeliverableForm> Saved() => Server.Sent<IExpectedDeliverableService, ExpectedDeliverableForm>(service => service.SaveAsync(default!, default));

    /// <summary><paramref name="text" /> without the marks that keep a typed name's direction to itself.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();
}

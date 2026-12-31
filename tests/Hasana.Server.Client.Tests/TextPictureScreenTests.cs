using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.Changes;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.LiveUpdates;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Pictures that a person puts in the description of a goal or a template, or in the introduction of a Form.</summary>
public sealed class TextPictureScreenTests : LocalisedContextBase
{
    private const long FORM = 73;
    private const string GOAL = "goal-description";
    private const string PROJECT_TEMPLATE = "template-description";
    private const string TEMPLATE_TASK = "template-task-description";
    private const string NEW_SUBTASK = "template-subtask-4-description";
    private const string INTRODUCTION = "form-introduction";
    private const string TEMPLATE_INTRODUCTION = "form-introduction of a template";
    private const string PICTURE = "![hero.png](hasana:attachment/31)";

    private static readonly OfferedFile HERO = new("a", "hero.png", 5);
    private static readonly OfferedFile SONG = new("b", "song.mp3", 6);
    private static readonly OfferedFile PLAN = new("c", "plan.pdf", 7);

    /// <summary>Each text that takes pictures only, and where they go.</summary>
    private static readonly (string Text, AttachmentPlace Place)[] PLACES =
    [
        (GOAL, new AttachmentPlace { GoalId = DefaultServerAnswers.GROWTH }),
        (PROJECT_TEMPLATE, new AttachmentPlace { ProjectTemplateId = TemplateAnswers.RELEASE }),
        (TEMPLATE_TASK, new AttachmentPlace { TaskTemplateId = TaskTemplateAnswers.TRAILER, IsInText = true }),
        (NEW_SUBTASK, new AttachmentPlace { TaskTemplateId = TaskTemplateAnswers.TRAILER, IsInText = true }),
        (INTRODUCTION, new AttachmentPlace { FormId = FORM, IsInText = true }),
        (TEMPLATE_INTRODUCTION, new AttachmentPlace { ProjectTemplateId = TemplateAnswers.RELEASE }),
    ];

    /// <summary>Each of those texts in each language.</summary>
    public static readonly TheoryData<string, string> TEXTS = new(PLACES.SelectMany(_ => new[] { "en", "ar" }, (place, code) => (place.Text, code)));

    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserFiles _files = new();
    private readonly StubChangeFeed _feed = new();

    public TextPictureScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        _files.Answer.AddRange([new SentFile(HERO.Name, HERO.Size, 31), new SentFile(SONG.Name, SONG.Size, 32), new SentFile(PLAN.Name, PLAN.Size, 33)]);
        TemplateAnswers.LetWorkOnProjects(Server);
        TemplateAnswers.AnswerParts(Server, TemplateAnswers.PARTS);
        Server.Answer<IProjectTemplateService, ProjectTemplateDetail>(service => service.GetTemplateAsync(0, default), TemplateAnswers.Release());
        Server.Answer<IProjectTemplatePartService, TemplateFormDetail>(service => service.GetFormAsync(0, default),
            new TemplateFormDetail(TemplateAnswers.RELEASE, Banner(TemplateAnswers.BANNER, 0), FormContentForm.From(Banner(TemplateAnswers.BANNER, 0)), 4, new LastSave("Sara", TemplateAnswers.CHANGED)));
        Server.Answer<ITaskTemplateService, TaskTemplateDetail>(service => service.GetTemplateAsync(0, default), TaskTemplateAnswers.Trailer());
        Server.Answer<ITaskTemplateService, IReadOnlyList<TeamChoice>>(service => service.GetAssigneeChoicesAsync(default), TaskTemplateAnswers.TEAMS);
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), Banner(FORM, DefaultServerAnswers.LAUNCH));
    }

    [Theory]
    [MemberData(nameof(TEXTS))]
    public async Task A_text_takes_a_picture_of_its_own_and_refuses_audio_and_other_files_by_name(string text, string code)
    {
        UseLanguage(code);
        (string button, string refused) = code == "en" ? ("Picture", "This text takes pictures only.") : ("صورة", "لا يقبل هذا النص إلا الصور.");
        IRenderedComponent<IComponent> page = Open(text);
        string id = IdOf(text);
        EditorSettings editor = Editor(text);
        Assert.Equal((true, button), (editor.CanTakeFiles, page.Find($"#{id}-file-pick").GetAttribute("aria-label")));
        Assert.Equal(string.Join(',', AttachmentMedia.PictureExtensions), page.Find($"#{id}-field input[type=file]").GetAttribute("accept"));

        await editor.FilesOffered([SONG, HERO, PLAN]);

        Assert.EndsWith(PICTURE, page.Find($"#{id}").GetAttribute("value"), StringComparison.Ordinal);
        Assert.Equal(FileDestination.For(PLACES.Single(place => place.Text == text).Place, DefaultServerAnswers.SIZE_LIMIT), Assert.Single(_files.Sent));
        string[] refusals = page.FindAll($"#{id}-field [role=alert]").Select(alert => alert.TextContent).ToArray();
        Assert.Equal(2, refusals.Length);
        Assert.All(refusals, refusal => Assert.Contains(refused, refusal, StringComparison.Ordinal));
        Assert.Contains(SONG.Name, refusals[0], StringComparison.Ordinal);
        Assert.Contains(PLAN.Name, refusals[1], StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "A picture could not be pasted. Copy it on its own, or choose it from your files.")]
    [InlineData("ar", "تعذّر لصق صورة. انسخها وحدها، أو اخترها من ملفاتك.")]
    public async Task A_paste_whose_picture_cannot_be_read_says_to_choose_it(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<IComponent> page = Open(GOAL);

        await Editor(GOAL).FilesLeftOut();

        Assert.Equal(words, page.Find($"#{GOAL}-uploads-unreadable").TextContent);
    }

    [Theory]
    [InlineData(GOAL)]
    [InlineData(INTRODUCTION)]
    public async Task A_picture_that_waited_for_its_scan_is_asked_for_again_once_that_ends(string text)
    {
        IRenderedComponent<IComponent> page = Open(text);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Drafts, DefaultServerAnswers.ADMIN.Id)));

        Assert.Equal(1, _textArea.FileRefreshCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_picture_that_arrives_after_the_page_closed_is_saved_at_the_end_of_the_text(bool isChangedMeanwhile)
    {
        SavedDescription saved = new("Grow it", "<p>Grow it</p>", DefaultServerAnswers.GROWTH_DETAIL.DescriptionVersion + 1);
        Server.Answer<IGoalService, SavedDescription>(service => service.DescribeAsync(default!, default), saved);
        TaskCompletionSource gate = new();
        _files.Gate = gate.Task;
        IRenderedComponent<IComponent> page = Open(GOAL);
        page.Find($"#{GOAL}").Input("Grow it");
        Task sending = Editor(GOAL).FilesOffered([HERO]);
        _textArea.IsGone = true;
        await DisposeComponentsAsync();
        if (isChangedMeanwhile)
            Server.Refuse<IGoalService>(service => service.DescribeAsync(default!, default), Refusal.DescriptionChangedMeanwhile);

        gate.SetResult();
        await sending;

        GoalDescriptionForm[] sent = Server.Sent<IGoalService, GoalDescriptionForm>(service => service.DescribeAsync(default!, default)).ToArray();
        Assert.Equal(["Grow it", $"Grow it {PICTURE}"], sent.Select(form => form.Description.TrimEnd()));
        Assert.Equal(saved.Version, sent[1].Over!.Version);
    }

    private static FormBuilderView Banner(long formId, long projectId) =>
        new(formId, new FormProject(projectId, "Launch", "Art", IsTakingAnswers: true), "Banner request", string.Empty, string.Empty, FormAudience.Nobody, [], "When do you need it?");

    private static string IdOf(string text) => text == TEMPLATE_INTRODUCTION ? INTRODUCTION : text;

    private EditorSettings Editor(string text) => _textArea.Started.Single(settings => settings.ToolbarId == $"{IdOf(text)}-toolbar");

    /// <summary>Shows the page of <paramref name="text" /> with its editor open.</summary>
    private IRenderedComponent<IComponent> Open(string text)
    {
        IRenderedComponent<IComponent> page = text switch
        {
            GOAL => Show<GoalPage>(page => page.Add(goal => goal.GoalId, DefaultServerAnswers.GROWTH)),
            PROJECT_TEMPLATE => Show<ProjectTemplatePage>(page => page.Add(template => template.TemplateId, TemplateAnswers.RELEASE)),
            INTRODUCTION => Show<FormBuilderPage>(page => page.Add(form => form.ProjectId, DefaultServerAnswers.LAUNCH).Add(form => form.FormId, FORM)),
            TEMPLATE_INTRODUCTION => Show<FormBuilderPage>(page => page.Add(form => form.TemplateId, TemplateAnswers.RELEASE).Add(form => form.FormId, TemplateAnswers.BANNER)),
            _ => Show<TaskTemplatePage>(page => page.Add(template => template.ProjectId, DefaultServerAnswers.LAUNCH).Add(template => template.TemplateId, TaskTemplateAnswers.TRAILER)),
        };
        if (text == NEW_SUBTASK)
        {
            page.Find("#template-subtask-add").Click();
            page.Find("#template-subtask-4").Change("Upload");
            page.Find("#template-subtask-4-details").Click();
        }
        else if (IdOf(text) != INTRODUCTION)
            page.Find($"#edit-{text}").Click();

        return page;
    }

    private IRenderedComponent<TPage> Show<TPage>(Action<ComponentParameterCollectionBuilder<TPage>> fill)
        where TPage : IComponent => Render<TPage>(parameters =>
    {
        fill(parameters);
        parameters.AddCascadingValue(DefaultServerAnswers.ADMIN);
    });
}

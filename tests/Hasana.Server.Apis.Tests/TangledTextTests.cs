using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Text that takes too much work to read is saved and shown as typed.</summary>
public sealed class TangledTextTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly string TANGLED = string.Concat(Enumerable.Repeat("[a](", 24_000));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _task;
    private long _project;
    private long _art;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace _workspace = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_tangled_description_is_saved_tells_whom_it_mentions_and_is_edited_from_what_was_shown()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));

        await _mona.DescribeAsync(_task, $"[x](hasana:person/{omar.Id}) {TANGLED}");

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal($"[@Omar Haddad](hasana:person/{omar.Id}) {TANGLED}", detail.Description);
        Assert.EndsWith($" {TANGLED}</p>\n", detail.DescriptionHtml);
        Assert.Equal(1, await _workspace.ToldAsync(omar, NoticeKind.MentionedYou));

        await _mona.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = "**Flat**", PreviousDescription = detail.Description }, Ct);
        Assert.Contains("<strong>Flat</strong>", (await _mona.Tasks.GetTaskAsync(_task, Ct)).DescriptionHtml);
    }

    [Fact]
    public async Task A_tangled_Status_update_is_posted_and_edited()
    {
        IStatusUpdateService updates = _workspace.Server.Api<IStatusUpdateService>(_mona.Browser);
        long id = await updates.PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one", CurrentProgress = TANGLED, NextSteps = "**Next**" }, Ct);

        StatusUpdateView shown = await updates.GetStatusUpdateAsync(id, Ct);
        await updates.EditAsync(new StatusUpdateEditForm
        {
            StatusUpdateId = id,
            Value = StatusUpdateValue.OnTrack,
            Title = "Week two",
            CurrentProgress = "**Now**",
            NextSteps = "Then",
            Previous = StatusUpdateContent<StatusUpdateValue>.Of(shown),
        }, Ct);

        Assert.Contains("<strong>Next</strong>", shown.NextStepsHtml);
        Assert.Equal(TANGLED, shown.CurrentProgress);
        Assert.Contains("<strong>Now</strong>", (await updates.GetStatusUpdateAsync(id, Ct)).CurrentProgressHtml);
    }

    [Fact]
    public async Task Who_may_not_read_the_task_is_refused_before_a_draft_or_comment_is_read()
    {
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (await _workspace.CreateTeamAsync("Sound"), TeamRole.Member));
        long hidden = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Secret release", (_art, ItemVisibility.Private)), "Hidden");
        string tooLong = new('a', Comment.MAX_BODY_LENGTH + 1);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _workspace.Server.Api<ICommentService>(huda.Browser).AddCommentAsync(new NewCommentForm { TaskId = hidden, Body = tooLong }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _workspace.Server.Api<IDraftService>(huda.Browser).SaveDraftAsync(new SaveDraftForm { TaskId = hidden, Kind = DraftKind.Comment, Text = tooLong }, Ct));
    }

    [Fact]
    public async Task Who_may_not_read_the_project_is_refused_before_a_text_of_it_is_read()
    {
        TestWorkspace.Member huda = await _workspace.AddPersonToAsync("Huda Karim", (await _workspace.CreateTeamAsync("Sound"), TeamRole.Member));
        long secret = await _mona.CreateProjectAsync("Secret release", (_art, ItemVisibility.Private));
        string tooLong = new('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1);

        ITaskTemplateService templates = _workspace.Server.Api<ITaskTemplateService>(_mona.Browser);
        long templateId = await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = secret, Name = "Launch" }, Ct);
        TaskTemplateForm template = TaskTemplateForm.From(await templates.GetTemplateAsync(templateId, Ct));
        template.Tasks[0].Description = tooLong;
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTaskTemplate, () => _workspace.Server.Api<ITaskTemplateService>(huda.Browser).ChangeTemplateAsync(template, Ct));

        IFormService forms = _workspace.Server.Api<IFormService>(_mona.Browser);
        FormContentForm form = FormContentForm.From(await forms.GetFormAsync(await forms.CreateFormAsync(new NewFormForm { ProjectId = secret, Name = "Banner request" }, Ct), Ct));
        form.Introduction = new string('a', Form.MAX_INTRODUCTION_LENGTH + 1);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => _workspace.Server.Api<IFormService>(huda.Browser).SaveFormAsync(form, Ct));

        IStatusUpdateService updates = _workspace.Server.Api<IStatusUpdateService>(_mona.Browser);
        long update = await updates.PostAsync(new NewStatusUpdateForm { ProjectId = secret, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);
        StatusUpdateEditForm edit = new()
        {
            StatusUpdateId = update,
            Value = StatusUpdateValue.OnTrack,
            Title = "Week two",
            CurrentProgress = tooLong,
            Previous = StatusUpdateContent<StatusUpdateValue>.Of(await updates.GetStatusUpdateAsync(update, Ct)),
        };
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => _workspace.Server.Api<IStatusUpdateService>(huda.Browser).EditAsync(edit, Ct));

        IRecordedDecisionService decisions = _workspace.Server.Api<IRecordedDecisionService>(_mona.Browser);
        DateOnly decidedOn = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(-1);
        RecordDecisionForm record = new() { ProjectId = secret, What = "Ship in May", DeciderIds = [_mona.Id], DecidedOn = decidedOn };
        RecordedDecisionEditForm decision = RecordedDecisionEditForm.Of(await decisions.GetAsync(await decisions.RecordAsync(record, Ct), Ct));
        (record.Why, decision.Why) = (tooLong, tooLong);
        IRecordedDecisionService hudas = _workspace.Server.Api<IRecordedDecisionService>(huda.Browser);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => hudas.RecordAsync(record, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRecordedDecision, () => hudas.EditAsync(decision, Ct));
    }
}

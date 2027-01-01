using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Deletion;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Deleting Forms, bringing them back and removing them for good.</summary>
public sealed class FormDeletionTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private IDeletionService Deletions => Of<IDeletionService>(Cast.Workspace.Admin);

    [Fact]
    public async Task A_form_is_deleted_by_the_lead_and_Dispatchers_of_its_team_and_those_above_and_by_nobody_else()
    {
        long kept = await Forms.OpenAsync();
        foreach (TestWorkspace.Member other in new[] { Cast.Mona, Cast.Omar })
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => DeleteAsync(other, kept));

        foreach (TestWorkspace.Member member in new[] { Cast.Lina, Cast.Sami, Cast.Dina })
        {
            long form = await Forms.OpenAsync();
            await DeleteAsync(member, form);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => DeleteAsync(member, form));
        }

        Assert.Equal([kept], (await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms.Select(form => form.Id));
    }

    [Fact]
    public async Task A_deleted_form_takes_no_answers_at_its_link_and_leaves_every_list()
    {
        long form = await Forms.OfferAsync("Banner request");
        Guid key = await Forms.KeyAsync(form);
        FormSubmission filled = await Forms.AnswerAsync((Cast.Omar, form, "Mural"));

        await DeleteAsync(Cast.Dina, form);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Forms.Of(Cast.Omar).GetOpenFormAsync(key, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Forms.Of(Cast.Omar).SendAsync(filled, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => new AttachmentCalls(Cast.Workspace, Cast.Omar).UploadAsync(new AttachmentPlace { FormId = form }, "hero.png"));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => Forms.Of(Cast.Dina).GetFormAsync(form, Ct));
        Assert.Empty((await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms);
        Assert.Empty(await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct));
        Assert.False(await Forms.Of(Cast.Omar).HasOfferedFormsAsync(Ct));
    }

    [Fact]
    public async Task Only_an_admin_restores_a_form_and_it_has_its_old_link_and_state()
    {
        long offered = await Forms.OfferAsync("Banner request");
        long closed = await Forms.OpenAsync(content => content.Name = "Print request");
        await Forms.SetAudienceAsync(closed, FormAudience.Nobody);
        Guid key = await Forms.KeyAsync(offered);
        foreach (long form in new[] { offered, closed })
            await DeleteAsync(Cast.Dina, form);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Of<IDeletionService>(Cast.Dina).RestoreAsync(Deleted(offered), Ct));
        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct), item => item.Id == offered);
        Assert.Equal((DeletedKind.Form, "Banner request", "Spring release", Cast.Dina.Id, null), (listed.Kind, listed.Name, listed.WithinName, listed.DeletedBy.Id, listed.DeletedWithin));

        foreach (long form in new[] { offered, closed })
            await RestoreAsync(form);

        Assert.Equal(key, await Forms.KeyAsync(offered));
        Assert.Equal(offered, Assert.Single(await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct)).Id);
        Assert.Equal("Banner request", (await Forms.Of(Cast.Omar).GetOpenFormAsync(key, Ct)).Name);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Forms.ReadAsync(Cast.Omar, closed));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => RestoreAsync(offered));
    }

    [Fact]
    public async Task A_deleted_Public_form_says_only_that_it_is_closed_and_is_public_again_once_restored()
    {
        long form = await OpenToAnyoneAsync();
        Guid key = await Forms.KeyAsync(form);
        PublicFormSubmission filled = await FillAsync(key);

        await DeleteAsync(Cast.Dina, form);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Outside.GetPublicFormAsync(key, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => SendFilledAsync(filled));

        await RestoreAsync(form);
        await SendAsync(form);
        Assert.Single(await TaskIdsAsync());
    }

    [Fact]
    public async Task A_form_open_when_deleted_comes_back_closed_when_its_team_was_retired_since()
    {
        long open = await Forms.OpenAsync();
        await DeleteAsync(Cast.Dina, open);
        await RetireArtAsync();

        await RestoreAsync(open);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => Forms.ReadAsync(Cast.Omar, open));
        Assert.Equal(FormAudience.Nobody, await AudienceAsync(open));
        Assert.Equal([ProjectActivityKind.FormRestored, ProjectActivityKind.FormClosed], (await ActivityAsync()).Take(2).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task A_restored_form_is_open_when_its_team_was_retired_and_is_back()
    {
        long open = await Forms.OpenAsync();
        await DeleteAsync(Cast.Dina, open);
        await RetireArtAsync();
        await Of<ITeamRemovalService>(Cast.Workspace.Admin).BringBackAsync(Cast.ArtId, Ct);

        await RestoreAsync(open);

        Assert.Equal(FormAudience.Organisation, await AudienceAsync(open));
    }

    [Fact]
    public async Task Everyones_drafts_go_with_their_files_and_do_not_return()
    {
        long form = await Forms.OpenAsync(content => content.Questions.Add(FormCast.Question(FormQuestionKind.Files, "Any files?")));
        long other = await Forms.OpenAsync();
        foreach (TestWorkspace.Member member in new[] { Cast.Omar, Cast.Mona })
            await SaveDraftAsync((member, form), await new AttachmentCalls(Cast.Workspace, member).UploadAsync(new AttachmentPlace { FormId = form }, "hero.png"));

        await new AttachmentCalls(Cast.Workspace, Cast.Omar).UploadAsync(new AttachmentPlace { FormId = form }, "loose.png");
        await SaveDraftAsync((Cast.Omar, other));

        await DeleteAsync(Cast.Dina, form);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Empty(await db.Attachments.IgnoreQueryFilters().ToListAsync(Ct));
        await RestoreAsync(form);

        Assert.Empty(await Of<IDraftService>(Cast.Mona).GetMyDraftsAsync(Ct));
        Assert.Equal(await Forms.KeyAsync(other), Assert.Single(await Of<IDraftService>(Cast.Omar).GetMyDraftsAsync(Ct)).Form!.Key);
    }

    [Fact]
    public async Task A_draft_saved_as_the_form_is_deleted_does_not_return_with_it()
    {
        long form = await Forms.OpenAsync();
        SaveFormDraftForm draft = await FillDraftAsync((Cast.Omar, form));

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => Of<IFormDraftService>(Cast.Omar).SaveFormDraftAsync(draft, Ct)),
            TestWorkspace.OutcomeAsync(() => DeleteAsync(Cast.Dina, form)));

        Assert.True(outcomes[0] is null or Refusal.FormClosed);
        Assert.Null(outcomes[1]);
        await RestoreAsync(form);
        Assert.Empty(await Of<IDraftService>(Cast.Omar).GetMyDraftsAsync(Ct));
    }

    [Fact]
    public async Task Tasks_keep_the_tie_to_a_deleted_form_and_its_filter_works_again_once_it_is_back()
    {
        long form = await Forms.OfferAsync("Banner request");
        long made = await Forms.SendAsync((Cast.Omar, form, "Mural"));
        long typed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Forms.FillInAsync((Cast.Mona, form, typed));

        await DeleteAsync(Cast.Dina, form);
        Assert.Equal("Mural", (await Cast.Mona.Tasks.GetTaskAsync(made, Ct)).Name);
        Assert.Contains(await Of<ITaskActivityService>(Cast.Mona).GetActivityAsync(typed, Ct), entry => entry.Kind == ActivityKind.FormFilledIn);

        await RestoreAsync(form);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal([made, typed], await db.FilledForms.Where(filled => filled.FormId == form).Select(filled => filled.TaskId).Order().ToListAsync(Ct));
    }

    [Fact]
    public async Task Project_activity_records_a_form_deleted_and_restored()
    {
        long form = await Forms.OpenAsync();
        await DeleteAsync(Cast.Sami, form);
        await RestoreAsync(form);

        Assert.Equal([(ProjectActivityKind.FormRestored, "Banner request"), (ProjectActivityKind.FormDeleted, "Banner request")], (await ActivityAsync()).Take(2).Select(entry => (entry.Kind, entry.ToLabelOrName)));
    }

    [Fact]
    public async Task A_restored_form_offers_the_options_its_linked_field_has_now()
    {
        long field = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        long form = await Forms.OpenAsync();
        CustomFieldSummary size = Assert.Single(await Cast.Mona.Fields.GetProjectFieldsAsync(Cast.ProjectId, Ct));
        await Forms.ChangeAsync(form, content => content.Questions.Add(FormQuestionForm.For(size)));
        await DeleteAsync(Cast.Dina, form);

        await Cast.Mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm
        {
            FieldId = field,
            Name = "Size",
            Options = [.. size.Options.Select(option => new FieldOptionAnswer(option.Id, option.Name)), new FieldOptionAnswer(null, "Huge")],
        }, Ct);
        await RestoreAsync(form);

        Assert.Equal(["Small", "Large", "Huge"], (await Forms.ReadAsync(Cast.Omar, form)).Questions.Single(question => question.Label == "Size").Options.Select(option => option.Name));
    }

    [Fact]
    public async Task A_project_takes_its_forms_and_their_drafts_along_and_brings_them_back()
    {
        long form = await Forms.OfferAsync("Banner request");
        await SaveDraftAsync((Cast.Omar, form));
        await Of<IDeletionService>(Cast.Sami).DeleteProjectAsync(Cast.ProjectId, Ct);

        Assert.Equal(DeletedKind.Project, Assert.Single(await Deletions.GetDeletedAsync(Ct)).Kind);
        Assert.Empty(await Of<IDraftService>(Cast.Omar).GetMyDraftsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeletedItem, () => RestoreAsync(form));

        await Deletions.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId }, Ct);
        Assert.Equal(form, Assert.Single(await Forms.Of(Cast.Omar).GetOfferedFormsAsync(new OfferedFormsQuery(), Ct)).Id);
        Assert.Single(await Of<IDraftService>(Cast.Omar).GetMyDraftsAsync(Ct));
    }

    [Fact]
    public async Task A_form_deleted_before_its_project_keeps_its_row_and_waits_for_the_project()
    {
        long form = await Forms.OpenAsync();
        await DeleteAsync(Cast.Dina, form);
        await Of<IDeletionService>(Cast.Sami).DeleteProjectAsync(Cast.ProjectId, Ct);

        DeletedItem listed = Assert.Single(await Deletions.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Form);
        Assert.Equal(new DeletedContainer(DeletedKind.Project, "Spring release"), listed.DeletedWithin);
        await TestWorkspace.AssertRefusedAsync(Refusal.DeletedWithin, () => RestoreAsync(form));

        await Deletions.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = Cast.ProjectId }, Ct);
        Assert.Empty((await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms);
        await RestoreAsync(form);
        Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms);
    }

    [Fact]
    public async Task A_full_project_does_not_stop_a_restore()
    {
        long form = await Forms.OpenAsync();
        await DeleteAsync(Cast.Dina, form);
        foreach (int number in Enumerable.Range(1, Form.MAX_PER_PROJECT))
            await Forms.Of(Cast.Dina).CreateFormAsync(new NewFormForm { ProjectId = Cast.ProjectId, Name = $"Form {number}" }, Ct);

        await RestoreAsync(form);

        Assert.Equal(Form.MAX_PER_PROJECT + 1, (await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms.Count);
    }

    [Fact]
    public async Task A_form_is_gone_after_30_days_or_at_once_when_an_admin_purges_it_and_its_tasks_stay()
    {
        long old = await Forms.OfferAsync("Banner request");
        long purged = await Forms.OfferAsync("Print request");
        long task = await Forms.SendAsync((Cast.Omar, old, "Mural"));
        await DeleteAsync(Cast.Dina, old);
        await DeleteAsync(Cast.Dina, purged);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Of<IDeletionService>(Cast.Dina).PurgeAsync(Deleted(purged), Ct));
        await Deletions.PurgeAsync(Deleted(purged), Ct);
        Assert.Equal([old], await StoredAsync());

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromDays(DeletionRetention.DAYS) - TimeSpan.FromHours(1));
        await PurgeExpiredAsync();
        Assert.Equal([old], await StoredAsync());
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        await PurgeExpiredAsync();

        Assert.Empty(await StoredAsync());
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.True(await db.Tasks.AnyAsync(item => item.Id == task, Ct));
    }

    [Fact]
    public async Task Two_people_deleting_a_form_at_once_delete_it_once()
    {
        long form = await Forms.OpenAsync();

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => DeleteAsync(Cast.Dina, form)), TestWorkspace.OutcomeAsync(() => DeleteAsync(Cast.Sami, form)));

        Assert.Equal([null, Refusal.UnknownForm], outcomes.Order());
        Assert.Single(await ActivityAsync(), entry => entry.Kind == ProjectActivityKind.FormDeleted);
    }

    [Fact]
    public async Task Deleting_and_restoring_reach_the_open_pages_of_the_project_and_the_senders_drafts()
    {
        long form = await Forms.OpenAsync();
        foreach (LiveItem watched in new[] { new LiveItem(LiveItemKind.Project, Cast.ProjectId), new LiveItem(LiveItemKind.Drafts, Cast.Omar.Id) })
        {
            await SaveDraftAsync((Cast.Omar, form));
            ChangeSignal signal = new();
            await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(watched, signal.SignalAsync);
            await DeleteAsync(Cast.Dina, form);
            await signal.WaitAsync();
            await signal.DrainAsync();
            await RestoreAsync(form);
            if (watched.Kind == LiveItemKind.Project)
                await signal.WaitAsync();
        }
    }

    private static DeletedItemForm Deleted(long formId) => new() { Kind = DeletedKind.Form, Id = formId };

    private T Of<T>(TestWorkspace.Member member) where T : class => Cast.Workspace.Server.Api<T>(member.Browser);

    private Task DeleteAsync(TestWorkspace.Member member, long formId) => Forms.Of(member).DeleteFormAsync(formId, Ct);

    private Task RestoreAsync(long formId) => Deletions.RestoreAsync(Deleted(formId), Ct);

    /// <summary>Completes Art's project, then has an admin retire Art, a minute from now.</summary>
    private async Task RetireArtAsync()
    {
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Of<IStatusUpdateService>(Cast.Mona).PostAsync(new NewStatusUpdateForm { ProjectId = Cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Done" }, Ct);
        await Of<ITeamRemovalService>(Cast.Workspace.Admin).RetireAsync(Cast.ArtId, Ct);
    }

    /// <summary>Has the sender begin to fill the Form in, with <paramref name="file" /> as the answer to its last question when it is given.</summary>
    private async Task SaveDraftAsync((TestWorkspace.Member Sender, long FormId) draft, long? file = null) =>
        await Of<IFormDraftService>(draft.Sender).SaveFormDraftAsync(await FillDraftAsync(draft, file), Ct);

    private async Task<SaveFormDraftForm> FillDraftAsync((TestWorkspace.Member Sender, long FormId) draft, long? file = null)
    {
        FormFilling filling = new(await Forms.ReadAsync(draft.Sender, draft.FormId), DateOnly.MinValue);
        filling.Answers[0].Line = "A banner";
        if (file is { } id)
            filling.Answers[^1].Files = [new AnswerFile("hero.png", id)];

        return filling.ToDraft();
    }

    private Task<IReadOnlyList<ProjectActivityView>> ActivityAsync() => Of<IProjectOverviewService>(Cast.Mona).GetActivityAsync(Cast.ProjectId, Ct);

    /// <summary>Who may send the Form, as Dina reads its project's list.</summary>
    private async Task<FormAudience> AudienceAsync(long formId) => (await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms.Single(form => form.Id == formId).Audience;

    private async Task PurgeExpiredAsync()
    {
        await using AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPurges>().PurgeExpiredAsync(Ct);
    }

    /// <summary>The ids of the Forms the database still holds, deleted ones included.</summary>
    private async Task<IReadOnlyList<long>> StoredAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Forms.IgnoreQueryFilters().Select(form => form.Id).ToListAsync(Ct);
    }
}

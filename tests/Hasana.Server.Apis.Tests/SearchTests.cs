using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Finding tasks, projects, teams and people, and what search leaves out.</summary>
public sealed class SearchTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _engLead = null!;
    private TestWorkspace.Member _admin = null!;
    private long _art;
    private long _engineering;
    private long _public;
    private long _private;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _public = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret plans", (_art, ProjectVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_task_is_found_by_its_name_description_comments_verdict_comments_decisions_text_fields_and_attachment_names()
    {
        long task = await _mona.QuickAddAsync(_public, "Alpha");
        await _mona.DescribeAsync(task, "Connect the payment gateway");
        await CommentAsync(task, "Send an invoice reminder");
        await UploadAsync(task, "contract.pdf");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { Name = "Wireframes", ReviewerIds = [_lina.Id] }] }, Ct);
        DeliverableView deliverable = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0];
        await _lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverable.Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Needs braces" }, Ct);
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which vendor?", DeciderId = _lina.Id }, Ct);
        DecisionRequestView request = (await _mona.Tasks.GetTaskAsync(task, Ct)).DecisionRequests!.Single();
        await _lina.DecisionRequests.DecideAsync(new DecideForm { TaskId = task, DecisionRequestId = request.Id, Version = request.Version, Outcome = DecisionOutcome.Answered, Answer = "Choose Acme" }, Ct);
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _public, Name = "Client" }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Text = "Zebra Ltd" }, Ct);

        foreach (string words in new[] { "alpha", "gateway", "reminder", "contract", "wireframes", "braces", "vendor", "acme", "zebra" })
            Assert.Equal([task], await TaskIdsAsync(_omar, words));
    }

    [Fact]
    public async Task Results_are_grouped_by_kind_with_the_first_few_of_each_and_the_whole_count()
    {
        for (int number = 1; number <= 7; number++)
            await _mona.QuickAddAsync(_public, $"Orion step {number}");

        await _mona.CreateProjectAsync("Orion", _art);
        await _workspace.CreateTeamAsync("Orion crew");
        await _workspace.AddPersonToAsync("Orion Haddad", (_art, TeamRole.Member));

        SearchResults results = await SearchAsync(_omar, "orion");

        Assert.Equal((SearchForm.PREVIEW_COUNT, 7, 1, 1, 1), (results.Tasks.Items.Count, results.Tasks.Total, results.Projects.Total, results.Teams.Total, results.People.Total));
        Assert.Equal("Orion Haddad", Assert.Single(results.People.Items).Name);
        SearchResults tasksOnly = await SearchAsync(_omar, new SearchForm { Text = "orion", Kind = SearchKind.Task });
        Assert.Equal((7, 0, 0, 0), (tasksOnly.Tasks.Items.Count, tasksOnly.Projects.Total, tasksOnly.Teams.Total, tasksOnly.People.Total));
    }

    [Fact]
    public async Task Every_word_has_to_match_each_anywhere_in_the_task_and_tasks_with_the_words_in_their_name_come_first()
    {
        long inBoth = await _mona.QuickAddAsync(_public, "Login form");
        await CommentAsync(inBoth, "Sara reviewed it");
        long inDescription = await _mona.QuickAddAsync(_public, "Billing");
        await _mona.DescribeAsync(inDescription, "Login for sara");
        await _mona.QuickAddAsync(_public, "Login only");
        long inName = await _mona.QuickAddAsync(_public, "Sara login fix");

        Assert.Equal([inName, inDescription, inBoth], await TaskIdsAsync(_omar, "login SARA"));
    }

    [Fact]
    public async Task Case_digits_Arabic_prefixes_word_forms_and_partial_words_are_ignored()
    {
        long sprint = await _mona.QuickAddAsync(_public, "SPRINT 12 Review");
        long book = await _mona.QuickAddAsync(_public, "تسليم الكتاب الجديد");
        long running = await _mona.QuickAddAsync(_public, "Running reports");
        long cafe = await _mona.QuickAddAsync(_public, "Café menu");

        Assert.Equal([sprint], await TaskIdsAsync(_omar, "sprint ١٢"));
        Assert.Equal([sprint], await TaskIdsAsync(_omar, "sprint 12 REVIEW"));
        Assert.Equal([book], await TaskIdsAsync(_omar, "كتاب"));
        Assert.Equal([book], await TaskIdsAsync(_omar, "والكتاب"));
        Assert.Equal([book], await TaskIdsAsync(_omar, "بالكتاب"));
        Assert.Equal([book], await TaskIdsAsync(_omar, "الكت"));
        Assert.Equal([running], await TaskIdsAsync(_omar, "runs"));
        Assert.Equal([running], await TaskIdsAsync(_omar, "repo"));
        Assert.Equal([running], await TaskIdsAsync(_omar, "nning"));
        Assert.Equal([cafe], await TaskIdsAsync(_omar, "cafe"));
        Assert.Equal([cafe], await TaskIdsAsync(_omar, "café"));
    }

    [Fact]
    public async Task What_the_searcher_may_not_read_is_left_out_and_not_counted()
    {
        long hidden = await _mona.QuickAddAsync(_private, "Moonshot budget");
        await CommentAsync(hidden, "Moonshot comment");
        await _mona.QuickAddAsync(_public, "Moonshot party");

        SearchResults seen = await SearchAsync(_omar, "moonshot");

        Assert.Equal(["Moonshot party"], seen.Tasks.Items.Select(task => task.Name));
        Assert.Equal(1, seen.Tasks.Total);
        Assert.Equal(2, (await SearchAsync(_mona, "moonshot")).Tasks.Total);
    }

    [Fact]
    public async Task A_private_project_is_found_only_by_those_who_may_read_it()
    {
        Assert.Empty((await SearchAsync(_omar, "secret")).Projects.Items);
        Assert.Equal([_private], (await SearchAsync(_mona, "secret")).Projects.Items.Select(project => project.Id));
        Assert.Equal([_private], (await SearchAsync(_admin, "secret")).Projects.Items.Select(project => project.Id));
    }

    [Fact]
    public async Task A_custom_field_value_counts_only_through_a_project_the_searcher_may_read()
    {
        long task = await _mona.QuickAddAsync(_private, "Quarterly numbers");
        await AssignToOmarAsync(task);
        await CommentAsync(task, "Ordinary words");
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _private, Name = "Budget code" }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Text = "Classified 77" }, Ct);

        Assert.Equal([task], await TaskIdsAsync(_omar, "ordinary"));
        Assert.Empty(await TaskIdsAsync(_omar, "classified"));
        Assert.Equal(0, (await SearchAsync(_omar, "classified 77")).Tasks.Total);
        Assert.Equal([task], await TaskIdsAsync(_mona, "classified"));
    }

    [Fact]
    public async Task A_deleted_task_and_what_is_in_it_is_not_found_until_it_is_restored()
    {
        long task = await _mona.QuickAddAsync(_public, "Hero banner");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Banner colours" }, Ct);
        await CommentAsync(task, "Pick a bolder banner");
        await UploadAsync(task, "banner-draft.png");
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_lina.Browser);
        IDeletionService adminDeletion = _workspace.Server.Api<IDeletionService>(_admin.Browser);

        await deletion.DeleteTaskAsync(task, Ct);

        Assert.Empty(await TaskIdsAsync(_omar, "banner"));
        Assert.Empty(await TaskIdsAsync(_omar, "bolder"));
        Assert.Empty(await TaskIdsAsync(_omar, "draft"));
        await adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        Assert.Equal(new[] { task, child }.Order(), (await TaskIdsAsync(_omar, "banner")).Order());
        Assert.Equal([task], await TaskIdsAsync(_omar, "bolder"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "draft"));
    }

    [Fact]
    public async Task A_deleted_comment_and_its_attachments_and_a_deleted_attachment_are_not_found_until_restored()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        long comment = await CommentAsync(task, "Remember the zeppelin");
        long attachment = await UploadAsync(task, "blueprint.pdf");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        IAttachmentService attachments = _workspace.Server.Api<IAttachmentService>(_mona.Browser);
        IDeletionService adminDeletion = _workspace.Server.Api<IDeletionService>(_admin.Browser);

        await comments.DeleteCommentAsync(comment, Ct);
        await attachments.RemoveAsync(attachment, Ct);

        Assert.Empty(await TaskIdsAsync(_omar, "zeppelin"));
        Assert.Empty(await TaskIdsAsync(_omar, "blueprint"));
        await comments.RestoreCommentAsync(comment, Ct);
        await adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachment }, Ct);
        Assert.Equal([task], await TaskIdsAsync(_omar, "zeppelin"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "blueprint"));
    }

    [Fact]
    public async Task The_attachment_of_a_deleted_comment_is_not_found_while_the_comment_is_deleted()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        long file = await Files(_mona).UploadAsync(new AttachmentPlace { TaskId = task, IsForComment = true }, "invoice-scan.png");
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long comment = await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "See the scan", AttachmentIds = [file] }, Ct);

        Assert.Equal([task], await TaskIdsAsync(_omar, "scan"));
        await comments.DeleteCommentAsync(comment, Ct);

        Assert.Empty(await TaskIdsAsync(_omar, "invoice"));
        await comments.RestoreCommentAsync(comment, Ct);
        Assert.Equal([task], await TaskIdsAsync(_omar, "invoice"));
    }

    [Fact]
    public async Task A_deleted_project_is_not_found_with_its_tasks_and_is_found_again_when_restored()
    {
        long project = await _mona.CreateProjectAsync("Garden redesign", _art);
        long task = await _mona.QuickAddAsync(project, "Plant tulips");
        IDeletionService adminDeletion = _workspace.Server.Api<IDeletionService>(_admin.Browser);

        await _workspace.Server.Api<IDeletionService>(_lina.Browser).DeleteProjectAsync(project, Ct);

        SearchResults gone = await SearchAsync(_omar, "garden tulips");
        Assert.Equal((0, 0), (gone.Projects.Total, gone.Tasks.Total));
        Assert.Empty(await TaskIdsAsync(_omar, "tulips"));
        await adminDeletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = project }, Ct);
        Assert.Equal([task], await TaskIdsAsync(_omar, "tulips"));
        Assert.Equal([project], (await SearchAsync(_omar, "garden")).Projects.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task A_task_another_project_lists_is_still_found_when_the_project_that_owned_it_is_deleted()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long task = await _mona.QuickAddAsync(_public, "Shared kite");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = other }, Ct);

        await _workspace.Server.Api<IDeletionService>(_lina.Browser).DeleteProjectAsync(_public, Ct);

        SearchResults found = await SearchAsync(_omar, "kite");
        TaskResult hit = Assert.Single(found.Tasks.Items);
        Assert.Equal((task, other, "Ideas"), (hit.Id, hit.ProjectId, hit.ProjectName));
    }

    [Fact]
    public async Task An_unposted_draft_attachment_is_not_found_until_its_comment_is_posted()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        long draft = await Files(_mona).UploadAsync(new AttachmentPlace { TaskId = task, IsForComment = true }, "sketchbook.png");

        Assert.Empty(await TaskIdsAsync(_mona, "sketchbook"));
        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Posted", AttachmentIds = [draft] }, Ct);

        Assert.Equal([task], await TaskIdsAsync(_omar, "sketchbook"));
    }

    [Fact]
    public async Task The_text_of_a_mention_or_an_inline_attachment_is_not_searched()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        await CommentAsync(task, $"Please look, [@Lina Haddad](hasana:person/{_lina.Id}) and ![wiring diagram](hasana:attachment/1) and [the spec](https://example.com/spec)");

        Assert.Empty(await TaskIdsAsync(_omar, "haddad"));
        Assert.Empty(await TaskIdsAsync(_omar, "wiring"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "spec"));
        Assert.Equal(1, (await SearchAsync(_omar, "haddad")).People.Total);
    }

    [Fact]
    public async Task People_are_found_by_name_and_email_and_a_deactivated_person_is_left_out()
    {
        Assert.Equal([_lina.Id], (await SearchAsync(_omar, "haddad")).People.Items.Select(person => person.Id));
        Assert.Equal([_lina.Id], (await SearchAsync(_omar, _lina.Email.Split('@')[0])).People.Items.Select(person => person.Id));

        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == _lina.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        Assert.Empty((await SearchAsync(_omar, "haddad")).People.Items);
    }

    [Fact]
    public async Task A_completed_task_and_a_subtask_are_found_and_a_renamed_task_is_found_by_its_new_name()
    {
        long task = await _mona.QuickAddAsync(_public, "Old name");
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pigeon hole" }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        Assert.Equal(WorkStatus.Done, Assert.Single((await SearchAsync(_omar, "old")).Tasks.Items).Status);
        Assert.Equal([child], await TaskIdsAsync(_omar, "pigeon"));
        await _mona.RenameAsync(task, "Fresh name");
        Assert.Empty(await TaskIdsAsync(_omar, "old"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "fresh"));
    }

    [Fact]
    public async Task A_task_readable_only_through_its_assignment_has_no_page_project()
    {
        long task = await _mona.QuickAddAsync(_private, "Private errand");
        await AssignToOmarAsync(task);

        TaskResult hit = Assert.Single((await SearchAsync(_omar, "errand")).Tasks.Items);

        Assert.Equal((task, null, null), (hit.Id, hit.ProjectId, hit.ProjectName));
    }

    [Fact]
    public async Task Blank_search_text_finds_nothing_and_text_that_is_too_long_is_refused()
    {
        await _mona.QuickAddAsync(_public, "Anything");

        Assert.True((await SearchAsync(_omar, "   ،، ")).IsEmpty);
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => SearchAsync(_omar, new string('a', SearchForm.MAX_TEXT_LENGTH + 1)));
    }

    private async Task AssignToOmarAsync(long taskId)
    {
        await _mona.AssignTeamAsync(taskId, _engineering);
        await _engLead.AssignAsync(taskId, _omar.Id);
    }

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, string text) => SearchAsync(member, new SearchForm { Text = text });

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, SearchForm form) => _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(form, Ct);

    private async Task<List<long>> TaskIdsAsync(TestWorkspace.Member member, string text) =>
        (await SearchAsync(member, new SearchForm { Text = text, Kind = SearchKind.Task })).Tasks.Items.Select(task => task.Id).ToList();

    private Task<long> CommentAsync(long taskId, string body) =>
        _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = taskId, Body = body }, Ct);

    private Task<long> UploadAsync(long taskId, string name) => Files(_mona).UploadAsync(new AttachmentPlace { TaskId = taskId }, name);

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_workspace, member);
}

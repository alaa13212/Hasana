using Hasana.Application.Comments;
using Hasana.Application.Import;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The approval subtasks of the Raw crawl: where the approver arrives as a person they become a Work review of the task.</summary>
public sealed class AsanaApprovalImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string PENDING_SUBTASK = """
        {"gid":"2020","name":"Sign off the layout","resource_subtype":"approval","approval_status":"pending","assignee":{"gid":"601","name":"Nour Aziz"},
        "created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-01T09:00:00.000Z","due_on":"2026-12-30"}
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lead = null!;
    private AsanaCrawlDriver _crawl = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkersWithScanner);
        _crawl = new AsanaCrawlDriver(_workspace);
        long team = await _workspace.CreateTeamAsync("Art");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("600", "Lina Haddad", "lina@example.com"), ("601", "Nour Aziz", "nour@example.com")]);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_pending_approval_of_a_person_opens_a_round_that_puts_the_task_in_review_and_pauses_its_due_date()
    {
        await LoadAsync(PENDING_SUBTASK);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.InReview, task.Status);
        Assert.True(task.IsWithReviewers);
        Assert.Equal(0, await db.Tasks.CountAsync(item => item.ParentId == task.Id, Ct));
        Deliverable deliverable = (await ReviewOfAsync(db, task)).Deliverables.Single();
        Assert.Equal("Sign off the layout", deliverable.Name);
        Assert.False(deliverable.IsOptional);
        long nour = await db.People.Where(person => person.Email == "nour@example.com").Select(person => person.Id).SingleAsync(Ct);
        long lina = await db.People.Where(person => person.Email == "lina@example.com").Select(person => person.Id).SingleAsync(Ct);
        Assert.Equal(nour, deliverable.Reviewers.Single().PersonId);
        ReviewRound round = deliverable.CurrentRound;
        Assert.Equal(lina, round.AuthorId);
        Assert.Equal(new DateOnly(2026, 12, 30), round.DueDate);
        Assert.Null(round.EndedAt);
        DueDatePause pause = await db.DueDatePauses.SingleAsync(item => item.TaskId == task.Id, Ct);
        Assert.Null(pause.ResumedAt);
        Assert.Equal(WorkStatus.InReview, task.Status);
    }

    [Fact]
    public async Task A_pending_approval_without_a_due_date_gets_the_default_review_due_date()
    {
        await LoadAsync(PENDING_SUBTASK.Replace(",\"due_on\":\"2026-12-30\"", string.Empty));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(ReviewDue.DEFAULT_WORKING_DAYS, (await ReviewOfAsync(db, task)).Deliverables.Single().CurrentRound.DueWorkingDays);
    }

    [Theory]
    [InlineData("approved", Verdict.Approve, "")]
    [InlineData("rejected", Verdict.Reject, "استُورد من Asana بلا تعليق")]
    [InlineData("changes_requested", Verdict.RequestChanges, "استُورد من Asana بلا تعليق")]
    public async Task A_decided_approval_is_history_with_its_verdict_and_changes_nothing_on_the_task(string status, Verdict verdict, string comment)
    {
        await LoadAsync(PENDING_SUBTASK.Replace("\"pending\"", $"\"{status}\"").Replace("\"due_on\"", "\"completed_at\":\"2025-02-03T09:00:00.000Z\",\"due_on\""));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.ToDo, task.Status);
        Assert.False(task.IsWithReviewers);
        Assert.Empty(await db.DueDatePauses.ToListAsync(Ct));
        ReviewRound round = (await ReviewOfAsync(db, task)).Deliverables.Single().CurrentRound;
        Assert.Equal(new DateTimeOffset(2025, 2, 3, 9, 0, 0, TimeSpan.Zero), round.EndedAt);
        ReviewVerdict given = round.Verdicts.Single();
        Assert.Equal(verdict, given.Kind);
        Assert.Equal(comment, given.Comment);
        Assert.Equal(new DateTimeOffset(2025, 2, 3, 9, 0, 0, TimeSpan.Zero), given.At);
    }

    [Fact]
    public async Task A_verdict_without_words_gets_them_in_the_organisations_language()
    {
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Organisations.ExecuteUpdateAsync(set => set.SetProperty(organisation => organisation.DefaultLanguage, Language.ENGLISH), Ct);

        await LoadAsync(PENDING_SUBTASK.Replace("\"pending\"", "\"rejected\""));

        await using HasanaDbContext check = _workspace.Server.OpenDatabase();
        Assert.Equal("Imported from Asana without a comment", await check.ReviewVerdicts.Select(verdict => verdict.Comment).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_decided_approval_of_a_deactivated_person_is_history_but_a_pending_one_stays_a_subtask()
    {
        string decided = PENDING_SUBTASK.Replace("\"601\"", "\"699\"").Replace("\"pending\"", "\"approved\"");
        string pending = PENDING_SUBTASK.Replace("\"2020\"", "\"2021\"").Replace("\"601\"", "\"699\"").Replace("Sign off the layout", "Waiting on a ghost");

        await LoadAsync(decided, pending);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.ToDo, task.Status);
        Assert.Equal(["Sign off the layout"], (await ReviewOfAsync(db, task)).Deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal(["Waiting on a ghost"], await db.Tasks.Where(item => item.ParentId == task.Id).Select(item => item.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_words_of_an_approver_show_as_they_were_written_in_Asana()
    {
        _crawl.Asana.Changed["tasks/2020/stories"] = """
            {"data":[{"gid":"4101","type":"comment","text":"# 2 is *not* <b>done</b>\nSee _notes_","created_by":{"gid":"601","name":"Nour Aziz"},"created_at":"2025-02-02T09:00:00.000Z"}]}
            """;

        await LoadAsync(PENDING_SUBTASK.Replace("\"pending\"", "\"changes_requested\""));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        TaskDetail detail = await _workspace.Admin.Tasks.GetTaskAsync(task.Id, Ct);
        Assert.Equal("<p dir=\"ltr\"># 2 is *not* &lt;b&gt;done&lt;/b&gt;<br />\nSee _notes_</p>", Assert.Single(detail.Review!.Deliverables[0].Rounds[0].Verdicts).CommentHtml.Trim());
    }

    [Fact]
    public async Task A_verdict_keeps_the_last_words_of_the_approver_and_the_other_comments_go_to_the_parent_task_under_the_approval_name()
    {
        _crawl.Asana.Changed["tasks/2020/stories"] = """
            {"data":[{"gid":"4101","type":"comment","text":"Needs a bigger logo","created_by":{"gid":"601","name":"Nour Aziz"},"created_at":"2025-02-02T09:00:00.000Z"},
            {"gid":"4102","type":"comment","text":"Not my job","created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-03T09:00:00.000Z"}]}
            """;

        await LoadAsync(PENDING_SUBTASK.Replace("\"pending\"", "\"changes_requested\""));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal("Needs a bigger logo", (await ReviewOfAsync(db, task)).Deliverables.Single().CurrentRound.Verdicts.Single().Comment);
        Assert.Equal(["**Sign off the layout**\n\nNot my job"], await db.Comments.Where(comment => comment.TaskId == task.Id && comment.Body.StartsWith("**")).Select(comment => comment.Body).ToListAsync(Ct));
        Assert.DoesNotContain(await db.Comments.Select(comment => comment.Body).ToListAsync(Ct), body => body.Contains("bigger logo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_name_of_an_approval_shows_above_its_comments_as_it_was_written_in_Asana()
    {
        _crawl.Asana.Changed["tasks/2020/stories"] = """
            {"data":[{"gid":"4102","type":"comment","text":"Not my job","created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-03T09:00:00.000Z"}]}
            """;

        await LoadAsync(PENDING_SUBTASK.Replace("Sign off the layout", "[Sign in](https://evil.example/) **now** &amp; ask [Nour](hasana:person/1)"));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        CommentView comment = Assert.Single(await _workspace.Server.Api<ICommentService>(_workspace.Admin.Browser).GetCommentsAsync(task.Id, Ct), view => view.BodyHtml.Contains("Not my job", StringComparison.Ordinal));
        Assert.Equal("<p dir=\"ltr\"><strong>[Sign in](<bdi dir=\"ltr\">https://evil.example/</bdi>) **now** &amp;amp; ask [Nour](hasana:person/1)</strong></p>\n<p dir=\"ltr\">Not my job</p>\n", comment.BodyHtml);
    }

    [Fact]
    public async Task The_attachments_of_an_approval_go_to_the_parent_task()
    {
        _crawl.Asana.Changed["attachments/2020"] = """
            {"data":[{"gid":"5101","name":"Layout brief","host":"external","view_url":"https://docs.example.com/layout","created_at":"2025-02-02T09:00:00.000Z"}]}
            """;

        await LoadAsync(PENDING_SUBTASK);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Attachment attachment = await db.Attachments.SingleAsync(item => item.Name == "Layout brief", Ct);
        Assert.Equal(task.Id, attachment.TaskId);
        Assert.Equal("https://docs.example.com/layout", attachment.Url);
    }

    [Fact]
    public async Task An_approval_of_someone_who_does_not_arrive_as_a_person_stays_a_subtask()
    {
        await LoadAsync(PENDING_SUBTASK.Replace("\"601\"", "\"699\""));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.ToDo, task.Status);
        Assert.Equal(["Sign off the layout"], await db.Tasks.Where(item => item.ParentId == task.Id).Select(item => item.Name).ToListAsync(Ct));
        Assert.Empty(await db.WorkReviews.ToListAsync(Ct));
        Assert.Contains(await _crawl.LossesAsync(), entry => (entry.Kind, entry.Subject) == (ImportReportKind.ApprovalPendingMadeTask, "Sign off the layout"));
    }

    [Fact]
    public async Task Several_approvals_make_one_deliverable_each_and_a_pending_one_leaves_the_decided_ones_holding_nothing_up()
    {
        string decided = PENDING_SUBTASK.Replace("\"2020\"", "\"2021\"").Replace("Sign off the layout", "Legal check").Replace("\"pending\"", "\"rejected\"");

        await LoadAsync(PENDING_SUBTASK, decided);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.InReview, task.Status);
        List<Deliverable> deliverables = (await ReviewOfAsync(db, task)).Deliverables.OrderBy(deliverable => deliverable.Name, StringComparer.Ordinal).ToList();
        Assert.Equal(["Legal check", "Sign off the layout"], deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal([true, false], deliverables.Select(deliverable => deliverable.IsOptional));
        Assert.Equal(ReviewOutcome.Pending, (await ReviewOfAsync(db, task)).Outcome);
    }

    [Fact]
    public async Task A_pending_approval_of_a_task_that_is_done_leaves_it_done()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","completed":true,"completed_at":"2025-03-01T10:00:00.000Z","num_subtasks":1}]}""";

        await LoadAsync(PENDING_SUBTASK);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(WorkStatus.Done, task.Status);
        Assert.False(task.IsWithReviewers);
        Assert.Empty(await db.DueDatePauses.ToListAsync(Ct));
        Assert.NotNull((await ReviewOfAsync(db, task)).Deliverables.Single().CurrentRound.EndedAt);
    }

    [Fact]
    public async Task Imported_reviews_tell_nobody()
    {
        await LoadAsync(PENDING_SUBTASK);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<NoticeKind> kinds = await db.InboxItems.Select(item => item.Kind).ToListAsync(Ct);
        Assert.DoesNotContain(kinds, kind => kind.ToString().StartsWith("Review", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_imported_approval_counts_in_My_report_only_once_someone_is_asked_in_Hasana()
    {
        await LoadAsync(PENDING_SUBTASK);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Deliverable deliverable = (await ReviewOfAsync(db, task)).Deliverables.Single();
        long nour = deliverable.Reviewers.Single().PersonId;
        Assert.Equal(0, await AskedAsync(nour));

        await _workspace.Server.Api<IReviewService>(_workspace.Server.CreateSessionBrowser(nour)).GiveVerdictAsync(
            new VerdictForm { TaskId = task.Id, DeliverableId = deliverable.Id, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Bigger logo" }, Ct);
        Assert.Equal(0, await AskedAsync(nour));

        await _lead.Reviews.ResubmitAsync(new ResubmitForm { TaskId = task.Id, DeliverableId = deliverable.Id }, Ct);
        Assert.Equal(1, await AskedAsync(nour));
    }

    private async Task<int> AskedAsync(long personId) =>
        (await _workspace.Server.Api<IReportService>(_workspace.Server.CreateSessionBrowser(personId)).GetMineAsync(new ReportQuery(), Ct)).Reviews.Asked;

    private async Task LoadAsync(params string[] subtasks)
    {
        _crawl.Asana.Changed.TryAdd("projects/1001/tasks", """{"data":[{"gid":"2001","name":"Build the hero","num_subtasks":1}]}""");
        _crawl.Asana.Changed["tasks/2001/subtasks"] = "{\"data\":[" + string.Join(",", subtasks) + "]}";
        await _crawl.CrawlAsync();
        long project = (await _crawl.Import.GetAsync(Ct)).Projects.Single().Id;
        await _workspace.Server.Api<IImportLoadService>(_workspace.Admin.Browser).StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        for (int attempt = 0; attempt < 400; attempt++)
        {
            if ((await _crawl.Import.GetAsync(Ct)).Load is { State: not ImportLoadState.Running } load)
            {
                Assert.Equal(ImportLoadState.Finished, load.State);
                return;
            }

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail($"The load of project {project} did not end.");
    }

    private static Task<WorkReview> ReviewOfAsync(HasanaDbContext db, TaskItem task) =>
        db.WorkReviews.Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Reviewers)
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts)
            .SingleAsync(review => review.TaskId == task.Id, Ct);
}

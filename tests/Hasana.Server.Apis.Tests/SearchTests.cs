using Hasana.Application.Pins;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Finding tasks, projects, teams and people, and what search leaves out; Recorded decisions are found in <see cref="RecordedDecisionSearchTests" />.</summary>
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
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_engineering, TeamRole.Member));
        _engLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_engineering, TeamRole.Lead));
        _admin = await _workspace.AddAdminAsync("Amal Admin");
        _public = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret plans", (_art, ItemVisibility.Private));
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
    public async Task A_guided_search_says_where_each_task_has_a_word_its_name_lacks()
    {
        long described = await _mona.QuickAddAsync(_public, "Alpha");
        await _mona.DescribeAsync(described, "Connect the **payment** gateway");
        long commented = await _mona.QuickAddAsync(_public, "Beta payment");
        await CommentAsync(commented, "The gateway is slow");
        long attached = await _mona.QuickAddAsync(_public, "Gamma");
        await UploadAsync(attached, "gateway_plan.pdf");
        long named = await _mona.QuickAddAsync(_public, "Gateway");
        long reviewed = await _mona.QuickAddAsync(_public, "Delta");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = reviewed, Deliverables = [new DeliverableForm { Name = "Gateway drawing", ReviewerIds = [_lina.Id] }] }, Ct);
        long decided = await _mona.QuickAddAsync(_public, "Epsilon");
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = decided, Question = "Which gateway?", DeciderId = _lina.Id }, Ct);
        long valued = await _mona.QuickAddAsync(_public, "Zeta");
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _public, Name = "Part" }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = valued, FieldId = field, Text = "Gateway Ltd" }, Ct);

        Dictionary<long, SearchExcerpt?> found = (await SearchAsync(_omar, new SearchForm { Text = "gateway", Kind = SearchKind.Task, ShouldGuide = true })).Tasks.Items.ToDictionary(task => task.Id, task => task.Excerpt);

        Assert.Equal(new SearchExcerpt(SearchPlace.Description, "Connect the payment ", "gateway", string.Empty), found[described]);
        Assert.Equal(new SearchExcerpt(SearchPlace.Comment, "The ", "gateway", " is slow"), found[commented]);
        Assert.Equal(new SearchExcerpt(SearchPlace.Attachment, string.Empty, "gateway", "_plan.pdf"), found[attached]);
        Assert.Equal(new SearchExcerpt(SearchPlace.Review, string.Empty, "Gateway", " drawing"), found[reviewed]);
        Assert.Equal(new SearchExcerpt(SearchPlace.Decision, "Which ", "gateway", "?"), found[decided]);
        Assert.Equal(new SearchExcerpt(SearchPlace.Field, string.Empty, "Gateway", " Ltd"), found[valued]);
        Assert.Null(found[named]);
        Assert.All((await SearchAsync(_omar, "gateway")).Tasks.Items, task => Assert.Null(task.Excerpt));
    }

    [Fact]
    public async Task A_guided_search_that_finds_nothing_shows_the_nearest_tasks_the_searcher_may_read()
    {
        long both = await _mona.QuickAddAsync(_public, "Weekly backup check");
        long one = await _mona.QuickAddAsync(_public, "Backup the server");
        await _mona.QuickAddAsync(_public, "Order lunch");
        await _mona.QuickAddAsync(_private, "Backup check of secrets");

        SearchResults near = await SearchAsync(_omar, new SearchForm { Text = "backup chek", ShouldGuide = true });
        Assert.Equal(NearMatch.Similar, near.Near);
        Assert.Equal([both, one], near.Tasks.Items.Select(task => task.Id));

        Assert.Equal([both], (await SearchAsync(_omar, new SearchForm { Text = "wekly", ShouldGuide = true })).Tasks.Items.Select(task => task.Id));
        long swapped = await _mona.QuickAddAsync(_public, "Send the emails");
        Assert.Equal([swapped], (await SearchAsync(_omar, new SearchForm { Text = "emials", ShouldGuide = true })).Tasks.Items.Select(task => task.Id));
        Assert.True((await SearchAsync(_omar, "backup chek")).IsEmpty);
        SearchResults nothing = await SearchAsync(_omar, new SearchForm { Text = "zzqx", ShouldGuide = true });
        Assert.Null(nothing.Near);
        Assert.True(nothing.IsEmpty);
        Assert.Null((await SearchAsync(_omar, new SearchForm { Text = "backup", ShouldGuide = true })).Near);
    }

    [Fact]
    public async Task A_task_found_tells_whether_the_reader_may_complete_it()
    {
        await _mona.QuickAddAsync(_public, "Orion step");

        Assert.True(Assert.Single((await SearchAsync(_lina, "orion")).Tasks.Items).CanChange);
        Assert.False(Assert.Single((await SearchAsync(_omar, "orion")).Tasks.Items).CanChange);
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
    public async Task A_custom_field_value_counts_while_the_field_is_listed_and_its_project_lists_the_task_or_one_above_it()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long parent = await _mona.QuickAddAsync(_public, "Quarterly numbers");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = other }, Ct);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Second quarter" }, Ct);
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _public, Name = "Client" }, Ct);
        foreach (long task in new[] { parent, child })
            await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = field, Text = "Zebra Ltd" }, Ct);

        Assert.Equal([child, parent], await TaskIdsAsync(_omar, "zebra"));
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = field }, Ct);
        Assert.Empty(await TaskIdsAsync(_omar, "zebra"));
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = field, IsListed = true }, Ct);
        Assert.Equal([child, parent], await TaskIdsAsync(_omar, "zebra"));
        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = parent, ProjectId = _public }, Ct);
        Assert.Empty(await TaskIdsAsync(_omar, "zebra"));
    }

    [Fact]
    public async Task An_attachment_counts_only_on_a_task_the_searcher_may_read_and_one_of_a_Private_note_or_a_project_never_does()
    {
        long hidden = await _mona.QuickAddAsync(_private, "Plain task");
        await UploadAsync(hidden, "moonshot-task.pdf");
        long note = await _workspace.Server.Api<IPrivateNoteService>(_mona.Browser).AddNoteAsync(Ct);
        await Files(_mona).UploadAsync(new AttachmentPlace { PrivateNoteId = note }, "moonshot-note.pdf");
        await Files(_mona).UploadAsync(new AttachmentPlace { ProjectId = _public }, "moonshot-project.pdf");

        Assert.Equal(0, (await SearchAsync(_omar, "moonshot")).Tasks.Total);
        Assert.Equal([hidden], await TaskIdsAsync(_mona, "moonshot"));
        await AssignToOmarAsync(hidden);
        Assert.Equal([hidden], await TaskIdsAsync(_omar, "moonshot"));
    }

    [Fact]
    public async Task A_word_found_in_very_many_places_gives_the_same_tasks_order_pages_and_count_as_a_rare_one()
    {
        long named = await _mona.QuickAddAsync(_public, "Walnut shelf");
        long commented = await _mona.QuickAddAsync(_public, "Shelf brackets");
        await CommentAsync(commented, "Try walnut");
        await _mona.QuickAddAsync(_private, "Walnut shelf surprise");

        await AssertFoundAsync();
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Database.ExecuteSqlAsync($"INSERT INTO comments (task_id, author_id, author_kind, body, created_at, search_text) SELECT task_id, author_id, author_kind, body, created_at, search_text FROM comments, generate_series(1, 1001) WHERE task_id = {commented}", Ct);
        await AssertFoundAsync();
        return;

        async Task AssertFoundAsync()
        {
            foreach (string words in new[] { "walnut", "walnut shelf" })
            {
                Assert.Equal([named, commented], await TaskIdsAsync(_omar, words));
                SearchGroup<TaskResult> second = (await SearchAsync(_omar, new SearchForm { Text = words, Kind = SearchKind.Task, Offset = 1, Count = 1 })).Tasks;
                Assert.Equal((commented, 2), (Assert.Single(second.Items).Id, second.Total));
                SearchGroup<TaskResult> past = (await SearchAsync(_omar, new SearchForm { Text = words, Kind = SearchKind.Task, Offset = 5 })).Tasks;
                Assert.Equal((0, 2), (past.Items.Count, past.Total));
            }
        }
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
        TaskResult result = Assert.Single(found.Tasks.Items);
        Assert.Equal((task, other, "Ideas"), (result.Id, result.ProjectId, result.ProjectName));
    }

    [Fact]
    public async Task A_found_task_tells_who_has_it_and_when_it_is_due()
    {
        long task = await _mona.QuickAddAsync(_public, "Shared kite");
        DateOnly due = new(2031, 3, 3);
        await _mona.AssignAsync(task, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = task, Due = new DateUpdate(due) }, Ct);

        TaskResult result = Assert.Single((await SearchAsync(_omar, "kite")).Tasks.Items);
        Assert.Equal((task, _mona.Id, due), (result.Row?.Id, result.Row?.Assignee?.Id, result.Row?.DueDate));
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
    public async Task Mention_text_is_not_searched_however_the_link_is_written_and_other_bracketed_text_is()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        string target = $"hasana:task/{task}";
        await CommentAsync(task, $"[#9 Fix [alphaone] now]({target})");
        await CommentAsync(task, $"[alphatwo][1]\n\n[1]: {target}");
        await CommentAsync(task, "[alphathree](hasana&#58;task/" + task + ")");
        await CommentAsync(task, $"[alphafour](hasana\\:task/{task})");
        await CommentAsync(task, $"[a `]` alphafive]({target})");
        await CommentAsync(task, $"array[zero and plainone [@Lina](hasana:person/{_lina.Id}) and [plaintwo](hasana:wiki/1)");

        foreach (string word in new[] { "alphaone", "alphatwo", "alphathree", "alphafour", "alphafive" })
            Assert.Empty(await TaskIdsAsync(_omar, word));

        Assert.Equal([task], await TaskIdsAsync(_omar, "plainone"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "plaintwo"));
    }

    [Fact]
    public async Task Text_with_thousands_of_unclosed_brackets_is_saved_and_searched()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        string log = string.Concat(Enumerable.Range(0, 2_800).Select(line => $"[INFO {line} start of line\n"));
        await _mona.DescribeAsync(task, log + "lastword");
        await CommentAsync(task, new string('[', 4_000) + " commentword");

        Assert.Equal([task], await TaskIdsAsync(_omar, "lastword"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "commentword"));
    }

    [Theory]
    [InlineData("وكتاب", "الكتاب")]
    [InlineData("البرنامج", "وبرنامج")]
    [InlineData("اليد", "يد")]
    public async Task An_Arabic_word_finds_the_same_word_written_with_other_attached_prefixes(string typed, string written)
    {
        long task = await _mona.QuickAddAsync(_public, $"مراجعة {written} الجديد");

        Assert.Equal([task], await TaskIdsAsync(_omar, typed));
    }

    [Fact]
    public async Task An_Arabic_word_does_not_find_a_word_it_only_ends_like()
    {
        await _mona.QuickAddAsync(_public, "تابع المشروع");

        Assert.Empty(await TaskIdsAsync(_omar, "كتاب"));
    }

    [Fact]
    public async Task One_and_two_letter_words_match_only_at_the_start_of_a_word()
    {
        long task = await _mona.QuickAddAsync(_public, "Login page for zebras");
        await _mona.QuickAddAsync(_public, "Nothing here");

        Assert.Equal([task], await TaskIdsAsync(_omar, "lo"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "z"));
        Assert.Empty(await TaskIdsAsync(_omar, "og"));
        Assert.Empty(await TaskIdsAsync(_omar, "e"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "ogin"));
    }

    [Theory]
    [InlineData("Go to market plan", "go to market")]
    [InlineData("Go to market plan", "to")]
    [InlineData("Go to market plan", "go to market pl")]
    [InlineData("Sign in page", "sign in page")]
    [InlineData("Add a search", "add s")]
    [InlineData("Add a search", "a")]
    [InlineData("Don't ship", "don't ship")]
    [InlineData("What the team does about it", "the about what")]
    [InlineData("What the team does about it", "wha")]
    public async Task A_common_short_word_in_the_text_is_found_like_any_other(string name, string typed)
    {
        long task = await _mona.QuickAddAsync(_public, name);
        await _mona.QuickAddAsync(_public, "Unrelated zzz");

        Assert.Equal([task], await TaskIdsAsync(_omar, typed));
    }

    [Fact]
    public async Task Words_either_side_of_a_code_block_are_separate_words()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        await CommentAsync(task, "before text\n\n```\nnpmfoo\n```\n\nafter");
        long other = await _mona.QuickAddAsync(_public, "Other task");
        await CommentAsync(other, "- item\n\n      indentedfoo\n\n- next");

        Assert.Equal([task], await TaskIdsAsync(_omar, "np"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "after"));
        Assert.Equal([task], await TaskIdsAsync(_omar, "text npmfoo after"));
        Assert.Equal([other], await TaskIdsAsync(_omar, "indented"));
        Assert.Equal([other], await TaskIdsAsync(_omar, "item indentedfoo next"));
    }

    [Fact]
    public async Task The_address_of_an_angle_bracket_link_is_searched_and_a_Hasana_one_is_not()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        await CommentAsync(task, $"See <https://npmfoo.example.com/x> and <hasana:task/{task}>");

        Assert.Equal([task], await TaskIdsAsync(_omar, "npmfoo"));
        Assert.Empty(await TaskIdsAsync(_omar, "hasana"));
    }

    [Fact]
    public async Task Every_word_up_to_the_twentieth_counts_however_long_and_later_ones_do_not()
    {
        string[] words = Enumerable.Range(1, 19).Select(number => $"w{number}x").ToArray();
        string longWord = new('q', 90);
        long both = await _mona.QuickAddAsync(_public, $"{string.Join(' ', words)} {longWord}");
        await _mona.QuickAddAsync(_public, string.Join(' ', words));
        await _mona.QuickAddAsync(_public, $"{string.Join(' ', words[..18])} {longWord}");

        Assert.Equal([both], await TaskIdsAsync(_omar, $"{string.Join(' ', words)} {longWord}"));
        Assert.Equal([both], await TaskIdsAsync(_omar, $"{string.Join(' ', words)} {longWord} {words[0]} absent"));
        Assert.Equal(0, (await SearchAsync(_omar, $"{string.Join(' ', words)} {new string('q', 91)}")).Tasks.Total);
    }

    [Theory]
    [InlineData("ʹ")]
    [InlineData("ˈx")]
    [InlineData("aːb")]
    [InlineData("ŉ")]
    [InlineData("ʼ ʼ")]
    [InlineData("x&y")]
    public async Task No_typed_text_makes_a_search_fail(string typed)
    {
        await _mona.QuickAddAsync(_public, "Anything at all");

        Assert.NotNull(await SearchAsync(_omar, typed));
    }

    [Fact]
    public async Task A_word_form_is_found_inside_a_file_name_a_path_and_a_dotted_word()
    {
        long task = await _mona.QuickAddAsync(_public, "Plain task");
        await UploadAsync(task, "final_report.docx");
        long other = await _mona.QuickAddAsync(_public, "Another task");
        await CommentAsync(other, "See docs/report/x");
        long third = await _mona.QuickAddAsync(_public, "Third task");
        await CommentAsync(third, "done.Meeting");

        Assert.Equal(new[] { other, task }.Order(), (await TaskIdsAsync(_omar, "reports")).Order());
        Assert.Equal([third], await TaskIdsAsync(_omar, "meetings"));
        Assert.Equal(new[] { other, task }.Order(), (await TaskIdsAsync(_omar, "report")).Order());
    }

    [Fact]
    public async Task A_found_project_says_whether_the_searcher_pinned_it()
    {
        long other = await _mona.CreateProjectAsync("Spring fair", _art);
        await _workspace.Server.Api<IPinService>(_omar.Browser).PinAsync(NewPinForm.OfProject(other), Ct);

        SearchResults found = await SearchAsync(_omar, "spring");

        Assert.Equal([(other, true), (_public, false)], found.Projects.Items.OrderBy(project => project.Name, StringComparer.Ordinal).Select(project => (project.Id, project.IsPinned)));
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

        TaskResult result = Assert.Single((await SearchAsync(_omar, "errand")).Tasks.Items);

        Assert.Equal((task, null, null), (result.Id, result.ProjectId, result.ProjectName));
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
        await _engLead.AcceptAsync(taskId, _omar.Id);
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

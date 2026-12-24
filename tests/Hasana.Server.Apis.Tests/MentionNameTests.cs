using System.Globalization;
using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Names of mentioned items are never stored, and are looked up for whoever reads the text.</summary>
public sealed class MentionNameTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string SECRET_TASK = "Zeppelin launch";
    private const string SECRET_PROJECT = "Zeppelin programme";
    private const string SECRET_FILE = "zeppelin.png";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _task;
    private long _secretProject;
    private long _secretTask;
    private long _secretFile;

    /// <summary>Mona may read everything, Huda may change the task and read nothing secret, and Omar may only read the task.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        long air = await _workspace.CreateTeamAsync("Air");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new() { TeamId = air, PersonId = _mona.Id, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        await StartSecretIdsApartAsync();
        long project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
        _secretProject = await _mona.CreateProjectAsync(SECRET_PROJECT, (air, ItemVisibility.Private));
        _secretTask = await _mona.QuickAddAsync(_secretProject, SECRET_TASK);
        _secretFile = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _secretTask }, SECRET_FILE);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_reader_who_may_not_change_the_task_gets_neither_a_name_nor_an_id_of_a_private_item()
    {
        await _mona.DescribeAsync(_task, Secrets());
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = Secrets() }, Ct);

        TaskDetail detail = await _omar.Tasks.GetTaskAsync(_task, Ct);
        IReadOnlyList<CommentView> comments = await Comments(_omar).GetCommentsAsync(_task, Ct);

        Assert.Equal((false, string.Empty, string.Empty), (detail.CanEdit, detail.Description, detail.StoredDescription));
        string sent = JsonSerializer.Serialize(detail) + JsonSerializer.Serialize(comments);
        Assert.DoesNotContain("eppelin", sent);
        Assert.DoesNotContain("hasana:", sent);
        foreach (long id in new[] { _secretProject, _secretTask, _secretFile })
            Assert.DoesNotContain(id.ToString(CultureInfo.InvariantCulture), sent);
        Assert.Contains("mention-private", detail.DescriptionHtml);
    }

    [Fact]
    public async Task An_editor_who_may_not_read_the_items_gets_private_words_and_saving_keeps_the_mentions()
    {
        await _mona.DescribeAsync(_task, Secrets());

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(_task, Ct);

        Assert.Equal($"[Private task](hasana:task/{_secretTask}) [Private project](hasana:project/{_secretProject}) ![Private attachment](hasana:attachment/{_secretFile})", detail.Description);
        await SaveAsync(_huda, ($"{detail.Description} done", detail.Description));
        Assert.Contains(SECRET_PROJECT, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Fact]
    public async Task The_private_words_are_in_the_readers_language()
    {
        await _mona.DescribeAsync(_task, Secrets());
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == _huda.Id).ExecuteUpdateAsync(person => person.SetProperty(item => item.Language, Language.ARABIC), Ct);

        Assert.Contains("[مهمة خاصة]", (await _huda.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Theory]
    [InlineData("See [SECRET](hasana:task/7 \"SECRET\") now", "See [](hasana:task/7) now")]
    [InlineData("![SECRET](hasana:attachment/7 'SECRET')", "![](hasana:attachment/7)")]
    [InlineData("[SECRET][a] [SECRET][] [b]\n\n[a]: hasana:task/7 \"SECRET\"\n[SECRET]: hasana:team/3\n[b]: <hasana:person/4> (SECRET)", "[](hasana:task/7) [](hasana:team/3) [](hasana:person/4)")]
    [InlineData("> - [SECRET\n>   SECRET](hasana:project/2)", "> - [](hasana:project/2)")]
    [InlineData("| a | b |\n|---|---|\n| [SECRET](hasana:task/7) | x [SECRET](hasana:team/3) |", "| a | b |\n|---|---|\n| [](hasana:task/7) | x [](hasana:team/3) |")]
    [InlineData("# [**SECRET** `SECRET`](hasana:task/7)", "# [](hasana:task/7)")]
    [InlineData("[SECRET](hasana:task/SECRET)", "[](hasana:task/0)")]
    [InlineData("- [ ] Rig\n- [x] Ask [SECRET](hasana:person/4)\n  1. [X] Nested", "- Rig\n- Ask [](hasana:person/4)\n  1. Nested")]
    [InlineData("[see][docs]\n\n[docs]: https://example.com/?ref=hasana:task/1", "[see][docs]\n\n[docs]: https://example.com/?ref=hasana:task/1")]
    [InlineData("[see][docs]\n\n[docs]: https://example.com \"hasana:task/7\"", "[see][docs]\n\n[docs]: https://example.com \"hasana:task/7\"")]
    [InlineData("`[a](hasana:task/7)` [b](https://example.com \"c\")\n\n    [d](hasana:task/7)", "`[a](hasana:task/7)` [b](https://example.com \"c\")\n\n    [d](hasana:task/7)")]
    public async Task A_stored_description_comment_and_draft_hold_no_name_or_title_of_a_mention(string typed, string stored)
    {
        await _mona.DescribeAsync(_task, typed);
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = typed }, Ct);
        await SaveDraftAsync(_mona, (DraftKind.Comment, typed));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(stored, (await db.Tasks.SingleAsync(task => task.Id == _task, Ct)).Description.TrimEnd());
        Assert.Equal(stored.Trim(), (await db.Comments.SingleAsync(Ct)).Body);
        Assert.Equal(stored, (await db.Drafts.SingleAsync(Ct)).Text.TrimEnd());
    }

    [Fact]
    public async Task The_editor_shows_the_current_name_and_a_name_with_brackets_survives_opening_and_saving()
    {
        long other = await _mona.QuickAddAsync(_secretProject, "Old");
        await _mona.DescribeAsync(_task, $"[x](hasana:task/{other}) [x](hasana:person/{_huda.Id})");
        await _mona.RenameAsync(other, "[WIP] a|b `tick <x>");

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        await SaveAsync(_mona, (detail.Description, detail.Description));

        Assert.Equal($"[#{other} \\[WIP\\] a\\|b \\`tick \\<x>](hasana:task/{other}) [@Huda Nasser](hasana:person/{_huda.Id})", detail.Description);
        TaskDetail again = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((detail.Description, detail.StoredDescription), (again.Description, again.StoredDescription));
        Assert.Equal($"[](hasana:task/{other}) [](hasana:person/{_huda.Id})", again.StoredDescription);
    }

    [Fact]
    public async Task People_with_different_access_save_one_after_the_other_and_a_real_change_between_is_still_refused()
    {
        await _mona.DescribeAsync(_task, $"[x](hasana:task/{_secretTask})");
        string monas = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description;
        string hudas = (await _huda.Tasks.GetTaskAsync(_task, Ct)).Description;
        Assert.NotEqual(monas, hudas);

        await SaveAsync(_huda, (hudas, hudas));
        await _mona.RenameAsync(_secretTask, "Renamed");
        await SaveAsync(_mona, ($"{monas} one", monas));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionChanged, () => SaveAsync(_huda, ($"{hudas} two", hudas)));

        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.DescriptionChanged && entry.Actor.Name == "Mona Al-Saud");
    }

    [Fact]
    public async Task A_save_that_changes_only_bracket_text_makes_no_entry_and_no_notice()
    {
        await _mona.DescribeAsync(_task, $"[x](hasana:person/{_huda.Id})");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        int notices = await NoticeCountAsync();

        await _mona.DescribeAsync(_task, $"[anything](hasana:person/{_huda.Id})");

        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.DescriptionChanged);
        Assert.Equal(notices, await NoticeCountAsync());
    }

    [Fact]
    public async Task Renaming_a_mentioned_item_while_the_description_is_open_leaves_the_unchanged_save_without_entry_or_notice()
    {
        await _mona.DescribeAsync(_task, $"[x](hasana:task/{_secretTask}) [x](hasana:person/{_huda.Id})");
        string opened = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        int notices = await NoticeCountAsync();

        await _mona.RenameAsync(_secretTask, "Renamed");
        await SaveAsync(_mona, (opened, opened));

        Assert.Single(await HistoryAsync(), entry => entry.Kind == ActivityKind.DescriptionChanged);
        Assert.Equal(notices, await NoticeCountAsync());
    }

    [Fact]
    public async Task View_changes_leaves_out_a_change_to_bracket_text()
    {
        await _mona.DescribeAsync(_task, $"[x](hasana:task/{_secretTask})\n\nFirst");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(6));
        await _mona.DescribeAsync(_task, $"[other](hasana:task/{_secretTask})\n\nSecond");
        ActivityView latest = (await HistoryAsync()).Where(entry => entry.Kind == ActivityKind.DescriptionChanged).MaxBy(entry => entry.At)!;

        DescriptionDiff diff = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetDescriptionChangesAsync(_task, latest.RevisionId!.Value, Ct);

        string changed = JsonSerializer.Serialize(diff.Lines.Where(line => line.Kind != DiffKind.Same));
        Assert.Contains("Second", changed);
        Assert.DoesNotContain("eppelin", changed);
        Assert.DoesNotContain("other", JsonSerializer.Serialize(diff));
    }

    [Theory]
    [InlineData("![shot](hasana:attachment/{0})", true)]
    [InlineData("[shot](hasana:attachment/{0})\n\n![](hasana:attachment/{0})", true)]
    [InlineData("See ![shot](hasana:attachment/{0})", false)]
    [InlineData("[x](hasana:task/{1}) ![shot](hasana:attachment/{0})", false)]
    public async Task A_deleted_comment_of_only_its_own_files_keeps_the_note_in_both_places(string typed, bool isWordless)
    {
        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "hero.png");
        long other = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "other.png");
        string body = string.Format(CultureInfo.InvariantCulture, typed, file, _secretTask);
        long comment = await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = body, AttachmentIds = [file, other] }, Ct);
        await new AttachmentCalls(_workspace, _mona).Service.RemoveAsync(other, Ct);
        await Comments(_mona).DeleteCommentAsync(comment, Ct);

        IReadOnlyList<DeletedItem> deleted = await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).GetDeletedAsync(Ct);

        Assert.Equal(isWordless, deleted.Single(item => item.Kind == DeletedKind.Comment).Name.Length == 0);
        Assert.Equal(isWordless, deleted.Single(item => item.Kind == DeletedKind.Attachment).DeletedWithin!.Name.Length == 0);
    }

    [Fact]
    public async Task Length_limits_count_the_stored_text()
    {
        await _mona.RenameAsync(_secretTask, new string('n', TaskItem.MAX_NAME_LENGTH));
        string mention = $"[](hasana:task/{_secretTask})";
        string stored = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH - mention.Length) + mention;
        await _mona.DescribeAsync(_task, stored);

        string opened = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description;
        Assert.True(opened.Length > TaskItem.MAX_DESCRIPTION_LENGTH);
        await SaveAsync(_mona, (opened, opened));
        await SaveDraftAsync(_mona, (DraftKind.Description, "b" + opened[1..]));
        await TestWorkspace.AssertRefusedAsync(Refusal.DescriptionTooLong, () => SaveAsync(_mona, (opened + "a", opened)));

        string named = $"[{new string('n', Comment.MAX_BODY_LENGTH)}](hasana:task/{_secretTask})";
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = named }, Ct);
        await SaveDraftAsync(_mona, (DraftKind.Comment, named));
        await TestWorkspace.AssertRefusedAsync(Refusal.CommentTooLong,
            () => Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = new string('a', Comment.MAX_BODY_LENGTH + 1) }, Ct));
    }

    [Fact]
    public async Task A_draft_whose_author_lost_access_is_restored_and_listed_with_private_words()
    {
        string typed = $"**Ask** [x](hasana:task/{_secretTask}) by [x](hasana:person/{_huda.Id})";
        await SaveDraftAsync(_mona, (DraftKind.Comment, typed));
        Assert.Contains(SECRET_TASK, (await DraftAsync(_mona, DraftKind.Comment))!.Text);
        Assert.Equal($"Ask #{_secretTask} {SECRET_TASK} by @Huda Nasser", Assert.Single(await Drafts(_mona).GetMyDraftsAsync(Ct)).Excerpt);

        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.TeamMemberships.Where(seat => seat.PersonId == _mona.Id).ExecuteDeleteAsync(Ct);

        Assert.StartsWith($"**Ask** [Private task](hasana:task/{_secretTask})", (await DraftAsync(_mona, DraftKind.Comment))!.Text);
        Assert.Equal("Ask Private task by @Huda Nasser", Assert.Single(await Drafts(_mona).GetMyDraftsAsync(Ct)).Excerpt);
    }

    [Fact]
    public async Task A_description_draft_that_differs_only_in_bracket_text_is_not_kept()
    {
        await _mona.DescribeAsync(_task, $"[x](hasana:task/{_secretTask})");

        Assert.Equal(0, await SaveDraftAsync(_mona, (DraftKind.Description, $"[other](hasana:task/{_secretTask})")));
    }

    [Fact]
    public async Task The_deleted_list_shows_plain_words_with_current_names()
    {
        long comment = await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = $"**Ask** [old](hasana:task/{_secretTask})" }, Ct);
        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "hero.png");
        long second = await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = $"See [old](hasana:task/{_secretTask})", AttachmentIds = [file] }, Ct);
        await new AttachmentCalls(_workspace, _mona).Service.RemoveAsync(file, Ct);
        await Comments(_mona).DeleteCommentAsync(comment, Ct);
        await Comments(_mona).DeleteCommentAsync(second, Ct);
        await _mona.RenameAsync(_secretTask, "Renamed");

        IReadOnlyList<DeletedItem> deleted = await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).GetDeletedAsync(Ct);

        Assert.Contains(deleted, item => item.Name == $"Ask #{_secretTask} Renamed");
        Assert.Equal($"See #{_secretTask} Renamed", deleted.Single(item => item.Kind == DeletedKind.Attachment).DeletedWithin!.Name);
    }

    /// <summary>Numbers what is made next in the millions, so an id is not found by chance in a response.</summary>
    private async Task StartSecretIdsApartAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE projects ALTER COLUMN id RESTART WITH 7310001; ALTER TABLE tasks ALTER COLUMN id RESTART WITH 8420001; ALTER TABLE attachments ALTER COLUMN id RESTART WITH 9530001;", Ct);
    }

    private string Secrets() => $"[{SECRET_TASK}](hasana:task/{_secretTask}) [{SECRET_PROJECT}](hasana:project/{_secretProject}) ![{SECRET_FILE}](hasana:attachment/{_secretFile})";

    private ICommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<ICommentService>(member.Browser);

    private IDraftService Drafts(TestWorkspace.Member member) => _workspace.Server.Api<IDraftService>(member.Browser);

    private Task SaveAsync(TestWorkspace.Member member, (string Description, string Previous) change) =>
        member.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = change.Description, PreviousDescription = change.Previous }, Ct);

    private Task<long> SaveDraftAsync(TestWorkspace.Member member, (DraftKind Kind, string Text) draft) =>
        Drafts(member).SaveDraftAsync(new SaveDraftForm { TaskId = _task, Kind = draft.Kind, Text = draft.Text }, Ct);

    private async Task<DraftView?> DraftAsync(TestWorkspace.Member member, DraftKind kind) =>
        (await Drafts(member).GetDraftAsync(new DraftQuery { TaskId = _task, Kind = kind }, Ct)).Draft;

    private Task<IReadOnlyList<ActivityView>> HistoryAsync() => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

    private async Task<int> NoticeCountAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.InboxItems.CountAsync(Ct);
    }
}

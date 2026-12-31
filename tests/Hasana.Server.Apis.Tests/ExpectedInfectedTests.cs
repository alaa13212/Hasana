using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Mona expects of Omar, handed over as a file that the malware scan then finds infected.</summary>
public sealed class ExpectedInfectedTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;
    private long _fileKind;

    private FakeClamAv Scanner => _cast.Workspace.Server.Scanner;

    public async ValueTask InitializeAsync()
    {
        _cast = await StudioCast.StartInAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkersWithScanner));
        await _cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _cast.ArtId, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
        _fileKind = (await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Print file").Id;
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task An_item_handed_over_as_an_infected_file_is_missing_again_and_its_assignee_who_uploaded_it_is_told_once()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Omar, hero);
        Assert.Equal((1, 1), await CountAsync(_cast.TaskId));
        Assert.False(await IsFoundMissingAsync());

        await FindInfectedAsync();

        Assert.Equal((0, 1), await CountAsync(_cast.TaskId));
        Assert.True(await IsFoundMissingAsync());
        ExpectedDeliverableView item = Assert.Single(await ItemsAsync(_cast.TaskId));
        Assert.Equal(ExpectedState.Missing, item.State);
        Assert.Empty(item.HandedOver.Attachments);
        Assert.Equal(ScanState.Infected, Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(_cast.TaskId, Ct)).Attachments!).Scan);
        InboxItemView told = Assert.Single(await _cast.ToldAsync(_cast.Omar, NoticeKind.ExpectedFileInfected, Ct));
        Assert.Equal("Malware was found in \u2068virus.png\u2069 on \u2068Sketch the hero\u2069. The file is blocked, so hand over a clean one for \u2068Hero\u2069", told.Text);
        Assert.Empty(await _cast.ToldAsync(_cast.Omar, NoticeKind.FileInfected, Ct));
        ActivityView entry = (await _cast.HistoryAsync(Ct))[0];
        Assert.Equal((ActivityKind.ExpectedDeliverableInfected, ActorKind.Hasana, "Hero", "virus.png"), (entry.Kind, entry.Actor.Kind, entry.To, entry.Reason));
    }

    [Fact]
    public async Task The_assignee_is_told_of_the_item_and_somebody_else_who_uploaded_the_file_of_the_file()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Rami, hero);

        await FindInfectedAsync();

        Assert.Single(await _cast.ToldAsync(_cast.Omar, NoticeKind.ExpectedFileInfected, Ct));
        Assert.Empty(await _cast.ToldAsync(_cast.Omar, NoticeKind.FileInfected, Ct));
        Assert.Single(await _cast.ToldAsync(_cast.Rami, NoticeKind.FileInfected, Ct));
        Assert.Empty(await _cast.ToldAsync(_cast.Rami, NoticeKind.ExpectedFileInfected, Ct));
    }

    [Fact]
    public async Task With_nobody_assigned_the_item_is_missing_and_only_whoever_uploaded_the_file_is_told()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        HoldScans();
        await UploadAsync(_cast.Huda, hero);

        await FindInfectedAsync();

        Assert.Equal((0, 1), await CountAsync(_cast.TaskId));
        Assert.Single(await _cast.ToldAsync(_cast.Huda, NoticeKind.FileInfected, Ct));
        foreach (TestWorkspace.Member member in new[] { _cast.Mona, _cast.Huda, _cast.Lina })
            Assert.Empty(await _cast.ToldAsync(member, NoticeKind.ExpectedFileInfected, Ct));
    }

    [Fact]
    public async Task On_a_closed_task_the_item_stays_delivered_also_once_it_is_reopened()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Omar, hero);
        await _cast.Workspace.SetStatusDirectlyAsync(_cast.TaskId, WorkStatus.Done);

        await FindInfectedAsync();

        Assert.Equal(ScanState.Infected, Assert.Single(Assert.Single(await ItemsAsync(_cast.TaskId)).HandedOver.Attachments).Scan);
        Assert.Equal((1, 1), await CountAsync(_cast.TaskId));
        Assert.Single(await _cast.ToldAsync(_cast.Omar, NoticeKind.FileInfected, Ct));
        Assert.Empty(await _cast.ToldAsync(_cast.Omar, NoticeKind.ExpectedFileInfected, Ct));

        await _cast.Workspace.SetStatusDirectlyAsync(_cast.TaskId, WorkStatus.InProgress);
        Assert.Equal((1, 1), await CountAsync(_cast.TaskId));
        await Expected(_cast.Omar).TakeBackAsync(KeyOf(hero), Ct);
        Assert.Equal((0, 1), await CountAsync(_cast.TaskId));
    }

    [Theory]
    [InlineData("en", "for \u2068Hero\u2069 and \u2068Icon\u2069")]
    [InlineData("ar", "لتسليم: \u2068Hero\u2069 و\u2068Icon\u2069")]
    public async Task Two_items_of_one_file_and_one_of_its_copy_on_another_task_follow_and_each_task_tells_its_assignee_once(string language, string named)
    {
        await _cast.Workspace.Server.Api<IPersonLanguageService>(_cast.Omar.Browser).SaveAsync(Language.Find(language), Ct);
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        long icon = await ExpectAsync(_cast.TaskId, "Icon");
        await AssignOmarAsync();
        HoldScans();
        long file = await UploadAsync(_cast.Omar, hero);
        await Expected(_cast.Omar).HandOverAsync(new HandOverForm(KeyOf(icon), AttachmentId: file), Ct);
        long copy = await RepeatAsync();
        long banner = await ExpectAsync(copy, "Banner");
        long copied = Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(copy, Ct)).Attachments!).Id;
        await Expected(_cast.Mona).HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(copy, banner), AttachmentId: copied), Ct);
        await _cast.Rami.AssignAsync(copy, _cast.Rami.Id);

        await FindInfectedAsync();

        Assert.Equal((0, 2), await CountAsync(_cast.TaskId));
        Assert.All(await ItemsAsync(copy), item => Assert.Equal(ExpectedState.Missing, item.State));
        Assert.Contains(named, Assert.Single(await _cast.ToldAsync(_cast.Omar, NoticeKind.ExpectedFileInfected, Ct)).Text);
        Assert.Equal(copy, Assert.Single(await _cast.ToldAsync(_cast.Rami, NoticeKind.ExpectedFileInfected, Ct)).TaskId);
        Assert.Equal(["Hero", "Icon"], (await _cast.HistoryAsync(Ct)).Where(entry => entry.Kind == ActivityKind.ExpectedDeliverableInfected).Select(entry => entry.To).Order());
    }

    [Fact]
    public async Task The_asking_side_hears_nothing_of_the_infected_file_and_again_once_a_clean_one_leaves_nothing_missing()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Omar, hero);
        InboxItemView first = Assert.Single(await _cast.ToldAsync(_cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver, Ct));
        await _cast.Workspace.Server.Api<IInboxService>(_cast.Mona.Browser).MarkSeenAsync(first.Id, Ct);

        await FindInfectedAsync();

        Assert.Empty(await _cast.ToldAsync(_cast.Mona, NoticeKind.ExpectedFileInfected, Ct));
        Assert.Equal(first.Id, Assert.Single(await _cast.ToldAsync(_cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver, Ct)).Id);

        Scanner.Held = null;
        await Files(_cast.Omar).UploadAsync(PlaceOf(hero), "clean.png");
        Assert.Equal(2, (await _cast.ToldAsync(_cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver, Ct)).Count);
    }

    [Fact]
    public async Task An_item_taken_back_before_the_scan_answers_is_left_alone_and_the_uploader_told_of_the_file()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Omar, hero);
        await Expected(_cast.Omar).TakeBackAsync(KeyOf(hero), Ct);

        await FindInfectedAsync();

        Assert.DoesNotContain(await _cast.HistoryAsync(Ct), entry => entry.Kind == ActivityKind.ExpectedDeliverableInfected);
        Assert.Empty(await _cast.ToldAsync(_cast.Omar, NoticeKind.ExpectedFileInfected, Ct));
        Assert.Single(await _cast.ToldAsync(_cast.Omar, NoticeKind.FileInfected, Ct));
    }

    [Fact]
    public async Task An_item_of_a_deleted_task_is_missing_once_the_task_is_restored()
    {
        long hero = await ExpectAsync(_cast.TaskId, "Hero");
        await AssignOmarAsync();
        HoldScans();
        await UploadAsync(_cast.Omar, hero);
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Mona.Browser).DeleteTaskAsync(_cast.TaskId, Ct);

        await FindInfectedAsync();

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _cast.TaskId }, Ct);
        Assert.Equal((0, 1), await CountAsync(_cast.TaskId));
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    /// <summary>Has Mona expect a file named <paramref name="name" /> on the task with <paramref name="taskId" />, and gives its id.</summary>
    private async Task<long> ExpectAsync(long taskId, string name)
    {
        await Expected(_cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = taskId, KindId = _fileKind, Name = name }, Ct);
        return (await ItemsAsync(taskId)).Single(item => item.Name == name).Id;
    }

    /// <summary>Has Mona ask Engineering for the task and Rami give it to Omar.</summary>
    private async Task AssignOmarAsync()
    {
        await _cast.Mona.AssignTeamAsync(_cast.TaskId, _cast.EngineeringId);
        await _cast.Rami.AcceptAsync(_cast.TaskId, _cast.Omar.Id);
    }

    /// <summary>Has the task repeat with its files, stands it open again and gives the id of the next copy.</summary>
    private async Task<long> RepeatAsync()
    {
        await _cast.Omar.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _cast.TaskId, Kind = RepeatKind.Monthly }, Ct);
        await _cast.Omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _cast.TaskId, Status = WorkStatus.Done }, Ct);
        await _cast.Workspace.SetStatusDirectlyAsync(_cast.TaskId, WorkStatus.InProgress);
        await using HasanaDbContext db = _cast.Workspace.Server.OpenDatabase();
        return await db.TaskActivities.Where(entry => entry.Kind == ActivityKind.CreatedByRepeat && entry.TargetId == _cast.TaskId).Select(entry => entry.TaskId).SingleAsync(Ct);
    }

    private AttachmentCalls Files(TestWorkspace.Member member) => new(_cast.Workspace, member);

    private ExpectedDeliverableKey KeyOf(long id) => new(_cast.TaskId, id);

    private AttachmentPlace PlaceOf(long id) => new() { TaskId = _cast.TaskId, ExpectedDeliverableId = id };

    /// <summary>Hands the Expected deliverable with <paramref name="id" /> over as a new infected file.</summary>
    private Task<long> UploadAsync(TestWorkspace.Member member, long id) =>
        Files(member).UploadAsync(PlaceOf(id), ("virus.png", new ByteArrayContent(Encoding.UTF8.GetBytes(FakeClamAv.INFECTED))));

    /// <summary>Has the scanner keep its answers until <see cref="FindInfectedAsync" />.</summary>
    private void HoldScans() => Scanner.Held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets the scanner answer, and waits until the infected content is gone.</summary>
    private Task FindInfectedAsync()
    {
        Scanner.Held!.SetResult();
        return _cast.Workspace.RunJobsUntilFilesKeptAsync(0);
    }

    private async Task<IReadOnlyList<ExpectedDeliverableView>> ItemsAsync(long taskId) => (await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Expected.Items;

    private async Task<(int Delivered, int Needed)> CountAsync(long taskId)
    {
        ExpectedProgress progress = (await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Expected.Progress;
        return (progress.Delivered, progress.Needed);
    }

    /// <summary>Whether the filter for missing items finds the task in its project.</summary>
    private async Task<bool> IsFoundMissingAsync()
    {
        FilterGroup missing = new() { Conditions = [new FilterCondition { Field = FilterField.ExpectedDeliverables, Operator = FilterOperator.Is, Values = [nameof(ExpectedOutcome.SomeMissing)] }] };
        return (await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId, Where = missing }, Ct)).Sections.SelectMany(section => section.Tasks).Any(task => task.Id == _cast.TaskId);
    }
}

using System.Text;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Handing over what Mona expects of Omar, taking it back and marking it Not needed.</summary>
public sealed class ExpectedHandOverTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    [Fact]
    public async Task A_file_a_link_a_picked_attachment_and_a_tick_each_hand_an_item_over()
    {
        long file = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        long link = await ExpectAsync(await KindAsync(DeliverableCarries.Link));
        long picked = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        long plain = await ExpectAsync(null);
        await SendToEngineeringAsync();
        long present = await Files(Cast.Omar).UploadAsync(new AttachmentPlace { TaskId = Cast.TaskId }, "present.png");
        Assert.Equal((0, 4), await CountAsync());

        await Files(Cast.Omar).UploadAsync(PlaceOf(file), "hero.png");
        Assert.Equal((1, 4), await CountAsync());
        await Files(Cast.Omar).Service.AddLinkAsync(new NewLinkForm { Place = PlaceOf(link), Url = "https://example.com/hero", Name = "Prototype" }, Ct);
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(picked), AttachmentId: present), Ct);
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(plain)), Ct);

        Assert.Equal((4, 4), await CountAsync());
        Assert.Equal(["hero.png", "Prototype", "present.png", null], (await ItemsAsync()).Select(item => item.HandedOver.Attachments.SingleOrDefault()?.Name));
        Assert.Equal(3, (await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments!.Count);
    }

    [Fact]
    public async Task An_approved_Deliverable_fills_an_item_added_later()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long link = await KindAsync(DeliverableCarries.Link);
        await Cast.Huda.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = Cast.TaskId, Deliverables = [new DeliverableForm { KindId = link, Name = "Hero", Link = "https://example.com/hero", ReviewerIds = [Cast.Lina.Id] }] }, Ct);
        long deliverable = (await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables[0].Id;
        long item = await ExpectAsync(link);
        HandOverForm form = new(KeyOf(item), DeliverableId: deliverable);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverable, () => Expected(Cast.Huda).HandOverAsync(form, Ct));

        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve }, Ct);
        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.InProgress);
        await Expected(Cast.Huda).HandOverAsync(form, Ct);

        ExpectedDeliverableView filled = Assert.Single(await ItemsAsync());
        Assert.Equal((ExpectedState.Delivered, "https://example.com/hero"), (filled.State, filled.HandedOver.Link));
    }

    [Fact]
    public async Task What_a_kind_does_not_carry_hands_nothing_over()
    {
        long file = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        long link = await ExpectAsync(await KindAsync(DeliverableCarries.Link));
        long plain = await ExpectAsync(null);

        Assert.Equal(
            [Refusal.DeliverableKindCarriesOther, Refusal.MissingDeliverableLink, Refusal.DeliverableKindCarriesOther, Refusal.UnknownAttachment, Refusal.UnknownAttachment, Refusal.UnknownExpectedDeliverable],
            [
                await TestWorkspace.OutcomeAsync(() => Files(Cast.Mona).Service.AddLinkAsync(new NewLinkForm { Place = PlaceOf(file), Url = "https://example.com" }, Ct)),
                await TestWorkspace.OutcomeAsync(() => Files(Cast.Mona).UploadAsync(PlaceOf(link), "hero.png")),
                await TestWorkspace.OutcomeAsync(() => Files(Cast.Mona).UploadAsync(PlaceOf(plain), "hero.png")),
                await TestWorkspace.OutcomeAsync(() => Expected(Cast.Mona).HandOverAsync(new HandOverForm(KeyOf(file)), Ct)),
                await TestWorkspace.OutcomeAsync(() => Expected(Cast.Mona).HandOverAsync(new HandOverForm(KeyOf(file), AttachmentId: TestWorkspace.UNKNOWN_ID), Ct)),
                await TestWorkspace.OutcomeAsync(() => Files(Cast.Mona).UploadAsync(PlaceOf(TestWorkspace.UNKNOWN_ID), "hero.png")),
            ]);
        Assert.Equal((0, 3), await CountAsync());
        Assert.Empty((await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments ?? []);
    }

    [Fact]
    public async Task An_item_somebody_approves_or_that_is_a_pull_request_is_not_handed_over_without_a_review()
    {
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = Cast.TaskId, Name = "Hero", Approver = ExpectedApprover.Person(Cast.Lina.Id) }, Ct);

        ExpectedDeliverableView item = Assert.Single(await ItemsAsync());

        Assert.Equal((false, true), (item.Rights.CanHandOver, item.Rights.CanMarkNotNeeded));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableNeedsReview, () => Expected(Cast.Mona).HandOverAsync(new HandOverForm(KeyOf(item.Id)), Ct));
    }

    [Fact]
    public async Task Taking_back_and_removing_the_file_both_make_the_item_missing_again()
    {
        long id = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        await SendToEngineeringAsync();
        long file = await Files(Cast.Omar).UploadAsync(PlaceOf(id), "hero.png");
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableHandedOver, () => Files(Cast.Omar).UploadAsync(PlaceOf(id), "again.png"));

        await Expected(Cast.Omar).TakeBackAsync(KeyOf(id), Ct);
        await Expected(Cast.Omar).TakeBackAsync(KeyOf(id), Ct);
        Assert.Equal((0, 1), await CountAsync());
        Assert.Equal([file], (await Cast.Omar.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments!.Select(attachment => attachment.Id));

        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(id), AttachmentId: file), Ct);
        Assert.Equal((1, 1), await CountAsync());
        await Files(Cast.Omar).Service.RemoveAsync(file, Ct);

        Assert.Equal((0, 1), await CountAsync());
        Assert.Equal(
            [ActivityKind.ExpectedDeliverableTakenBack, ActivityKind.ExpectedDeliverableHandedOver, ActivityKind.ExpectedDeliverableTakenBack, ActivityKind.ExpectedDeliverableHandedOver],
            (await HistoryAsync()).Where(entry => entry.Kind is ActivityKind.ExpectedDeliverableTakenBack or ActivityKind.ExpectedDeliverableHandedOver).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task The_asking_side_changes_and_removes_a_handed_over_item_only_once_it_is_taken_back()
    {
        long id = await ExpectAsync(null);
        await SendToEngineeringAsync();
        ExpectedDeliverableForm change = ExpectedDeliverableForm.From(Assert.Single(await ItemsAsync()), Cast.TaskId);
        change.Note = "Three sizes";
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(id)), Ct);

        Assert.False(Assert.Single(await ItemsAsync()).Rights.CanChange);
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableHandedOver, () => Expected(Cast.Mona).SaveAsync(change, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableHandedOver, () => Expected(Cast.Mona).RemoveAsync(KeyOf(id), Ct));

        await Expected(Cast.Omar).TakeBackAsync(KeyOf(id), Ct);
        await Expected(Cast.Mona).SaveAsync(change, Ct);
        await Expected(Cast.Mona).RemoveAsync(KeyOf(id), Ct);
        Assert.Empty(await ItemsAsync());
    }

    [Fact]
    public async Task Marking_an_item_Not_needed_asks_why_leaves_the_count_and_tells_the_asking_side()
    {
        long hero = await ExpectAsync(null);
        await ExpectAsync(null);
        await SendToEngineeringAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingNotNeededReason, () => MarkAsync(hero, " "));

        await MarkAsync(hero, " The page is gone ");

        ExpectedDeliverableView marked = (await ItemsAsync())[0];
        Assert.Equal((ExpectedState.NotNeeded, "The page is gone"), (marked.State, marked.NotNeededReason));
        Assert.Equal((0, 1), await CountAsync());
        InboxItemView told = Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverableNotNeeded));
        Assert.Equal("\u2068Omar Salem\u2069 marked “\u2068Hero\u2069” on \u2068Sketch the hero\u2069 as not needed", told.Text);
        Assert.Equal("The page is gone", (await HistoryAsync())[0].Reason);
        await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverableNotNeeded, () => Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(hero)), Ct));
    }

    [Fact]
    public async Task The_asking_side_a_lead_and_whoever_marked_it_put_an_item_back_and_others_may_not()
    {
        long id = await ExpectAsync(null);
        await SendToEngineeringAsync();

        foreach (TestWorkspace.Member member in new[] { Cast.Mona, Cast.Rami, Cast.Omar })
        {
            await MarkAsync(id, "The page is gone");
            await TestWorkspace.AssertRefusedAsync(Refusal.ExpectedDeliverablePutBackNotAllowed, () => Expected(Cast.Huda).PutBackAsync(KeyOf(id), Ct));
            Assert.True((await member.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected.Items[0].Rights.CanPutBack);
            await Expected(member).PutBackAsync(KeyOf(id), Ct);
            Assert.Equal((0, 1), await CountAsync());
        }
    }

    [Fact]
    public async Task The_asking_side_hears_once_when_the_last_missing_item_is_handed_over()
    {
        long first = await ExpectAsync(null);
        long gone = await ExpectAsync(null);
        long last = await ExpectAsync(null);
        await SendToEngineeringAsync();
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(first)), Ct);
        await MarkAsync(gone, "The page is gone");
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));

        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(last)), Ct);

        InboxItemView told = Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Equal("\u2068Omar Salem\u2069 handed over the last thing you expect on \u2068Sketch the hero\u2069", told.Text);
        await Expected(Cast.Omar).TakeBackAsync(KeyOf(last), Ct);
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(last)), Ct);
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Empty(await ToldAsync(Cast.Omar, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Theory]
    [InlineData("en", "marked “\u2068Link\u2069” on", "marked “\u2068Logo\u2069” on")]
    [InlineData("ar", "«\u2068رابط\u2069»", "«\u2068Logo\u2069»")]
    public async Task Each_Not_needed_notice_names_its_item_and_gives_its_reason_also_after_a_later_one(string language, string named, string later)
    {
        await Cast.Workspace.Server.Api<IPersonLanguageService>(Cast.Mona.Browser).SaveAsync(Language.Find(language), Ct);
        long link = (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind is { Carries: DeliverableCarries.Link, IsBuiltIn: true }).Id;
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = Cast.TaskId, KindId = link }, Ct);
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = Cast.TaskId, Name = "Logo" }, Ct);
        IReadOnlyList<ExpectedDeliverableView> items = await ItemsAsync();
        await SendToEngineeringAsync();

        await MarkAsync(items[0].Id, "The page is gone");
        await MarkAsync(items[1].Id, "Brand has one");
        await using (HasanaDbContext db = Cast.Workspace.Server.OpenDatabase())
            await db.InboxItems.Where(item => item.Kind == NoticeKind.ExpectedDeliverableNotNeeded).ExecuteUpdateAsync(update => update.SetProperty(item => item.CreatedAt, item => item.CreatedAt.AddDays(1)), Ct);

        IReadOnlyList<InboxItemView> told = (await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverableNotNeeded)).OrderBy(item => item.Id).ToList();
        Assert.Equal(["The page is gone", "Brand has one"], told.Select(item => item.Note));
        Assert.Contains(named, told[0].Text);
        Assert.Contains(later, told[1].Text);
    }

    [Fact]
    public async Task Somebody_of_the_asking_side_who_hands_the_last_item_over_or_marks_it_is_not_told()
    {
        long first = await ExpectAsync(null);
        long last = await ExpectAsync(null);

        await Expected(Cast.Mona).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(first), Reason = "Gone" }, Ct);
        await Expected(Cast.Mona).HandOverAsync(new HandOverForm(KeyOf(last)), Ct);

        Assert.Equal((1, 1), await CountAsync());
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverableNotNeeded));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Marking_or_removing_the_last_missing_item_does_not_say_that_it_was_handed_over(bool isRemoved)
    {
        long first = await ExpectAsync(null);
        long last = await ExpectAsync(null);
        await SendToEngineeringAsync();
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(first)), Ct);

        await (isRemoved ? Expected(Cast.Mona).RemoveAsync(KeyOf(last), Ct) : MarkAsync(last, "The page is gone"));

        Assert.Equal((1, 1), await CountAsync());
        Assert.Empty(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Fact]
    public async Task One_file_hands_two_items_over_and_restoring_it_leaves_both_missing()
    {
        long kind = await KindAsync(DeliverableCarries.File);
        long first = await ExpectAsync(kind);
        long second = await ExpectAsync(kind);
        await SendToEngineeringAsync();
        long file = await Files(Cast.Omar).UploadAsync(PlaceOf(first), "hero.png");
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(second), AttachmentId: file), Ct);
        Assert.Equal((2, 2), await CountAsync());

        await Files(Cast.Omar).Service.RemoveAsync(file, Ct);
        Assert.Equal((0, 2), await CountAsync());
        await RestoreAsync(file);

        Assert.Equal((0, 2), await CountAsync());
        Assert.All(await ItemsAsync(), item => Assert.Empty(item.HandedOver.Attachments));
        Assert.Contains((await Cast.Omar.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments!, attachment => attachment.Id == file);
    }

    [Fact]
    public async Task An_item_handed_over_as_Wizard_answers_is_missing_once_their_file_goes()
    {
        long item = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        await SendToEngineeringAsync();
        long round = await Files(Cast.Omar).UploadAsync(new AttachmentPlace { TaskId = Cast.TaskId }, ("checkout.json", new ByteArrayContent(Encoding.UTF8.GetBytes(WizardFiles.ROUND))));
        long first = await AnswerAsync(round, 4);
        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(item), AttachmentId: first), Ct);

        long second = await AnswerAsync(round, 5);
        Assert.Equal((0, 1), await CountAsync());

        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(item), AttachmentId: second), Ct);
        await RestoreAsync(first);
        Assert.Equal((0, 1), await CountAsync());

        await Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(item), AttachmentId: first), Ct);
        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.Done);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => Files(Cast.Omar).Service.RemoveAsync(first, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => RestoreAsync(second));
        Assert.Equal((1, 1), await CountAsync());

        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.InProgress);
        await Files(Cast.Omar).Service.RemoveAsync(first, Ct);
        Assert.Equal((0, 1), await CountAsync());
    }

    [Fact]
    public async Task An_item_filled_by_an_approved_Deliverable_is_missing_once_its_round_loses_the_file()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long kind = await KindAsync(DeliverableCarries.File);
        long file = await Files(Cast.Huda).UploadAsync(new AttachmentPlace { TaskId = Cast.TaskId, IsForReviewRequest = true }, "hero.png");
        await Cast.Huda.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = Cast.TaskId,
            Deliverables = [new DeliverableForm { KindId = kind, Name = "Hero", Files = [new DeliverableFile(file, "hero.png")], ReviewerIds = [Cast.Lina.Id] }, new DeliverableForm { Name = "Copy", ReviewerIds = [Cast.Lina.Id] }],
        }, Ct);
        long deliverable = (await Cast.Lina.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Review!.Deliverables[0].Id;
        await Cast.Lina.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Cast.TaskId, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Approve }, Ct);
        long item = await ExpectAsync(kind);
        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(item), DeliverableId: deliverable), Ct);
        Assert.Equal("hero.png", Assert.Single(Assert.Single(await ItemsAsync()).HandedOver.Attachments).Name);

        await Files(Cast.Huda).Service.RemoveAsync(file, Ct);

        Assert.Equal((0, 1), await CountAsync());
        Assert.Contains(await HistoryAsync(), entry => entry.Kind == ActivityKind.ExpectedDeliverableTakenBack);
    }

    [Fact]
    public async Task On_a_closed_task_only_what_hands_nothing_over_offers_to_be_taken_off()
    {
        long id = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        long handed = await Files(Cast.Mona).UploadAsync(PlaceOf(id), "hero.png");
        long other = await Files(Cast.Mona).UploadAsync(new AttachmentPlace { TaskId = Cast.TaskId }, "notes.txt");
        Assert.Equal([handed, other], await RemovableAsync());

        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.Done);

        Assert.Equal([other], await RemovableAsync());
        await Files(Cast.Mona).Service.RemoveAsync(other, Ct);
    }

    [Fact]
    public async Task Of_two_last_items_handed_over_at_once_one_tells_the_asking_side()
    {
        long first = await ExpectAsync(null);
        long second = await ExpectAsync(null);
        await SendToEngineeringAsync();

        await Task.WhenAll(Expected(Cast.Omar).HandOverAsync(new HandOverForm(KeyOf(first)), Ct), Expected(Cast.Rami).HandOverAsync(new HandOverForm(KeyOf(second)), Ct));

        Assert.Equal((2, 2), await CountAsync());
        Assert.Single(await ToldAsync(Cast.Mona, NoticeKind.ExpectedDeliverablesHandedOver));
    }

    [Fact]
    public async Task One_item_handed_over_twice_at_once_takes_one_file()
    {
        long id = await ExpectAsync(await KindAsync(DeliverableCarries.File));

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => Files(Cast.Mona).UploadAsync(PlaceOf(id), "one.png")),
            TestWorkspace.OutcomeAsync(() => Files(Cast.Lina).UploadAsync(PlaceOf(id), "two.png")));

        Assert.Equal([null, Refusal.ExpectedDeliverableHandedOver], outcomes.Order());
        Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments!);
    }

    [Fact]
    public async Task Nothing_changes_on_a_closed_task_nor_by_somebody_who_may_not_change_it()
    {
        long id = await ExpectAsync(await KindAsync(DeliverableCarries.File));
        await SendToEngineeringAsync();
        TestWorkspace.Member reader = await Cast.Workspace.AddPersonToAsync("Dana Omar", (await Cast.Workspace.CreateTeamAsync("Sound"), TeamRole.Member));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Expected(reader).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = "Gone" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Files(reader).UploadAsync(PlaceOf(id), "hero.png"));
        long file = await Files(Cast.Omar).UploadAsync(PlaceOf(id), "hero.png");
        await Cast.Workspace.SetStatusDirectlyAsync(Cast.TaskId, WorkStatus.Done);

        Assert.Equal(default, Assert.Single(await ItemsAsync()).Rights);
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => Expected(Cast.Omar).TakeBackAsync(KeyOf(id), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ClosedTaskExpectedNotChanged, () => Files(Cast.Omar).Service.RemoveAsync(file, Ct));
        Assert.Equal((1, 1), await CountAsync());
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private AttachmentCalls Files(TestWorkspace.Member member) => new(Cast.Workspace, member);

    private ExpectedDeliverableKey KeyOf(long id) => new(Cast.TaskId, id);

    private AttachmentPlace PlaceOf(long id) => new() { TaskId = Cast.TaskId, ExpectedDeliverableId = id };

    /// <summary>The id of a kind of Art that carries <paramref name="carries" />, added first for a file.</summary>
    private async Task<long> KindAsync(DeliverableCarries carries)
    {
        if (carries != DeliverableCarries.File)
            return await Cast.Workspace.KindIdAsync(Cast.ArtId, carries);

        string name = $"Print file {Guid.NewGuid()}";
        await Cast.Lina.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = Cast.ArtId, Name = name, Carries = carries }, Ct);
        return (await Cast.Lina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == name).Id;
    }

    /// <summary>Has Mona expect something of the kind with <paramref name="kindId" />, null for none, and gives its id.</summary>
    private async Task<long> ExpectAsync(long? kindId)
    {
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = Cast.TaskId, KindId = kindId, Name = "Hero" }, Ct);
        return (await ItemsAsync())[^1].Id;
    }

    /// <summary>Has Omar answer the Wizard round with <paramref name="round" /> and finish it, and gives the id of the file of answers.</summary>
    private async Task<long> AnswerAsync(long round, int size)
    {
        IWizardRoundService rounds = Cast.Workspace.Server.Api<IWizardRoundService>(Cast.Omar.Browser);
        await rounds.AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("size") { Number = size }), Ct);
        return await rounds.FinishAsync(round, Ct);
    }

    private Task RestoreAsync(long attachment) =>
        Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = attachment }, Ct);

    /// <summary>The ids of the attachments of the task that Mona is offered to take off.</summary>
    private async Task<IEnumerable<long>> RemovableAsync() =>
        (await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Attachments!.Where(attachment => attachment.CanRemove).Select(attachment => attachment.Id);

    private Task MarkAsync(long id, string reason) =>
        Expected(Cast.Omar).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(id), Reason = reason }, Ct);

    private async Task<IReadOnlyList<ExpectedDeliverableView>> ItemsAsync() => (await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected.Items;

    private async Task<(int Delivered, int Needed)> CountAsync()
    {
        ExpectedProgress progress = (await Cast.Mona.Tasks.GetTaskAsync(Cast.TaskId, Ct)).Expected.Progress;
        return (progress.Delivered, progress.Needed);
    }

    private async Task<IReadOnlyList<ActivityView>> HistoryAsync() =>
        (await Cast.Workspace.Server.Api<ITaskActivityService>(Cast.Mona.Browser).GetActivityAsync(new TaskActivityQuery { ItemId = Cast.TaskId, Mode = FeedMode.All }, Ct)).Items;

    /// <summary>What <paramref name="member" /> is told of <paramref name="kind" /> across every Inbox queue.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member, NoticeKind kind)
    {
        List<InboxItemView> told = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            told.AddRange((await Cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Where(item => item.Kind == kind));

        return told;
    }

    /// <summary>Has Mona ask Engineering for the task and Rami give it to Omar.</summary>
    private async Task SendToEngineeringAsync()
    {
        await Cast.Mona.AssignTeamAsync(Cast.TaskId, Cast.EngineeringId);
        await Cast.Rami.AcceptAsync(Cast.TaskId, Cast.Omar.Id);
    }
}

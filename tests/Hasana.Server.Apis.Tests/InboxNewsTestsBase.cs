using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Reads what the Inboxes of the Art team say of a task that Huda asked the team for.</summary>
public abstract class InboxNewsTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtReviewersCast Cast { get; private set; } = null!;

    /// <summary>The task Huda asked Art for, which waits in its Intake.</summary>
    protected long Asked { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Cast = await ArtReviewersCast.StartAsync(postgres);
        Asked = await RequestAsync("Sketch the hero");
    }

    public async ValueTask DisposeAsync()
    {
        await Cast.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>The given day of December 2026; the tests start on Tuesday the 8th in a Sunday to Thursday work week.</summary>
    protected static DateOnly Day(int day) => new(2026, 12, day);

    protected void GoTo(int day) => Cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - Cast.Workspace.Server.Clock.GetUtcNow());

    protected async Task<long> RequestAsync(string name)
    {
        long task = await Cast.Huda.QuickAddAsync(Cast.ProjectId, name);
        await Cast.Huda.AssignTeamAsync(task, Cast.ArtId);
        return task;
    }

    private protected IInboxService InboxOf(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IInboxService>(member.Browser);

    /// <summary>The items about a task in every queue of the member's Inbox, that one or <see cref="Asked" />.</summary>
    private protected async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member, long? taskId = null)
    {
        List<InboxItemView> items = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            items.AddRange(await InboxOf(member).GetItemsAsync(queue, Ct));

        return items.Where(item => item.TaskId == (taskId ?? Asked)).ToList();
    }

    private protected async Task<IEnumerable<NoticeKind>> KindsAsync(TestWorkspace.Member member) => (await ItemsAsync(member)).Select(item => item.Kind);

    /// <summary>The words of the member's items of <paramref name="kind" /> about <see cref="Asked" />, without the marks that isolate names.</summary>
    private protected async Task<IReadOnlyList<string>> WordsAsync(TestWorkspace.Member member, NoticeKind kind) =>
        (await ItemsAsync(member)).Where(item => item.Kind == kind).Select(item => item.Text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal)).ToList();

    private protected Task CommentAsync(TestWorkspace.Member author, string body) =>
        Cast.Workspace.Server.Api<ICommentService>(author.Browser).AddCommentAsync(new NewCommentForm { TaskId = Asked, Body = body }, Ct);

    private protected Task<StatusChangeResult> StatusAsync(TestWorkspace.Member member, WorkStatus status) =>
        member.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = Asked, Status = status }, Ct);

    private protected async Task VerdictAsync(TestWorkspace.Member reviewer, (Verdict Verdict, string Comment) given) =>
        await reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = Asked, DeliverableId = await reviewer.FirstDeliverableIdAsync(Asked), Round = 1, Verdict = given.Verdict, Comment = given.Comment }, Ct);

    /// <summary>Ends the offer to undo the change <paramref name="member" /> made.</summary>
    private protected Task EndAsync(TestWorkspace.Member member, (Guid Token, OneRowPerTaskTests.HeldEnd End) offer) => offer.End switch
    {
        OneRowPerTaskTests.HeldEnd.Closed => member.Undo.CloseAsync(offer.Token, Ct),
        OneRowPerTaskTests.HeldEnd.Undone => member.Undo.UndoAsync(offer.Token, Ct),
        _ => Cast.Workspace.ExpireDateChangesAsync(),
    };
}

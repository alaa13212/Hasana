using Hasana.Application.Agents;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>The words of Verdicts, the context of Decision requests and the decider's words as Rich text with Mentions.</summary>
public sealed class ReviewTextTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _lina = null!;
    private long _art;
    private long _task;

    private string AskOmar => $"Ask [@x](hasana:person/{_omar.Id})";

    /// <summary>Mona and Huda work in Art, which Lina leads and whose Private project holds a task; Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.AgentTools);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        long project = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_words_of_a_Verdict_show_formatted_and_whoever_they_mention_is_told_and_follows()
    {
        await AnswerReviewAsync(Verdict.RequestChanges, $"**Darker** please. {AskOmar} and [Art](hasana:team/{_art})");

        string words = Assert.Single(await VerdictsAsync()).CommentHtml;
        Assert.Contains("<strong>Darker</strong>", words, StringComparison.Ordinal);
        Assert.Contains("Omar Haddad", words, StringComparison.Ordinal);
        Assert.Equal("⁨Huda Nasser⁩ mentioned you in a review of ⁨Sketch the hero⁩", (await OnlyItemAsync(_omar)).Text);
        Assert.Equal("⁨Huda Nasser⁩ mentioned your team ⁨Art⁩ in a review of ⁨Sketch the hero⁩", (await OnlyItemAsync(_lina)).Text);
        Assert.Equal(_task, (await _omar.Tasks.GetTaskAsync(_task, Ct)).Id);
    }

    [Fact]
    public async Task Whoever_a_Verdict_would_tell_is_told_only_of_its_Mention_of_them()
    {
        await AnswerReviewAsync(Verdict.RequestChanges, $"[@x](hasana:person/{_mona.Id}) darker please");

        Assert.Equal("⁨Huda Nasser⁩ mentioned you in a review of ⁨Sketch the hero⁩", (await OnlyItemAsync(_mona)).Text);
    }

    [Fact]
    public async Task A_Verdict_is_found_by_its_words_and_not_by_its_marks()
    {
        await AnswerReviewAsync(Verdict.Comment, "Too **zep**pelin [here](https://example.com/quasar)");

        Assert.Equal(1, await FoundAsync("zeppelin"));
        Assert.Equal(0, await FoundAsync("quasar"));
    }

    [Fact]
    public async Task The_words_of_a_Verdict_may_be_longer_typed_than_stored_by_the_names_in_them()
    {
        string words = string.Concat(Enumerable.Repeat($"[@{new string('x', 60)}](hasana:person/{_omar.Id}) ", 100));
        Assert.True(words.Length > ReviewVerdict.MAX_COMMENT_LENGTH);

        await AnswerReviewAsync(Verdict.Comment, words);

        Assert.Contains("Omar Haddad", Assert.Single(await VerdictsAsync()).CommentHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_context_of_a_Decision_request_shows_formatted_and_tells_only_whom_a_change_newly_mentions()
    {
        DecisionRequestForm form = Asking($"- Ships *soon*\n\n{AskOmar}");
        await _mona.DecisionRequests.AskAsync(form, Ct);

        DecisionRequestView asked = await DecisionAsync();
        Assert.Contains("<em>soon</em>", asked.Rounds[0].ContextHtml, StringComparison.Ordinal);
        Assert.Contains($"[@Omar Haddad](hasana:person/{_omar.Id})", asked.Rounds[0].Context, StringComparison.Ordinal);
        Assert.Equal("⁨Mona Al-Saud⁩ mentioned you in a decision on ⁨Sketch the hero⁩", (await OnlyItemAsync(_omar)).Text);
        Assert.Equal("⁨Mona Al-Saud⁩ asked you to decide on ⁨Sketch the hero⁩", (await OnlyItemAsync(_huda)).Text);

        await _omar.Followers.UnfollowTaskAsync(_task, Ct);
        form.DecisionRequestId = asked.Id;
        form.Context = $"{asked.Rounds[0].Context} or [@y](hasana:person/{_lina.Id})";
        await _mona.DecisionRequests.ChangeAsync(form, Ct);

        Assert.Single(await ItemsAsync(_lina));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task Asking_again_tells_only_whom_the_context_newly_mentions()
    {
        DecisionRequestForm form = Asking(AskOmar);
        await _mona.DecisionRequests.AskAsync(form, Ct);
        await _omar.Followers.UnfollowTaskAsync(_task, Ct);
        DecisionRequestView asked = await DecisionAsync();
        DecideForm sendBack = Answering((asked, _task), "What does it cost?");
        sendBack.Outcome = DecisionOutcome.RevisionAsked;
        await _huda.DecisionRequests.DecideAsync(sendBack, Ct);

        form.DecisionRequestId = asked.Id;
        form.Context = $"{asked.Rounds[0].Context} or [@y](hasana:person/{_lina.Id})";
        await _mona.DecisionRequests.AskAsync(form, Ct);

        Assert.Single(await ItemsAsync(_lina));
        Assert.Empty(await ItemsAsync(_omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));
    }

    [Fact]
    public async Task The_deciders_words_show_formatted_and_whoever_they_mention_is_told_and_follows()
    {
        await _mona.DecisionRequests.AskAsync(Asking(string.Empty), Ct);

        await DecideAsync($"Go **flat**. {AskOmar}");

        Assert.Contains("<strong>flat</strong>", (await DecisionAsync()).Rounds[0].AnswerHtml, StringComparison.Ordinal);
        Assert.Equal("⁨Huda Nasser⁩ mentioned you in a decision on ⁨Sketch the hero⁩", (await OnlyItemAsync(_omar)).Text);
        Assert.Equal(_task, (await _omar.Tasks.GetTaskAsync(_task, Ct)).Id);
    }

    [Fact]
    public async Task An_agent_reads_the_texts_as_Markdown()
    {
        await AnswerReviewAsync(Verdict.RequestChanges, $"**Darker** {AskOmar}");
        await _mona.DecisionRequests.AskAsync(Asking("Ships *soon*"), Ct);
        await DecideAsync("Go **flat**");
        Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        AgentTask task = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });

        AgentVerdict verdict = Assert.Single(Assert.Single(task.Review).Verdicts);
        Assert.Equal(("Huda Nasser", 1, Verdict.RequestChanges, $"**Darker** Ask [@Omar Haddad](hasana:person/{_omar.Id})"), (verdict.Reviewer, verdict.Round, verdict.Verdict, verdict.Comment));
        AgentDecisionRequest decision = Assert.Single(task.DecisionRequests!);
        Assert.Equal(("Which style?", "Ships *soon*", DecisionOutcome.Answered, "Go **flat**"), (decision.Question, decision.Context, decision.Outcome!.Value, decision.Answer));
    }

    private static DecideForm Answering((DecisionRequestView Decision, long TaskId) asked, string words) => new()
    {
        TaskId = asked.TaskId,
        DecisionRequestId = asked.Decision.Id,
        Version = asked.Decision.Version,
        Outcome = DecisionOutcome.Answered,
        Answer = words,
    };

    private DecisionRequestForm Asking(string context) => new() { TaskId = _task, Question = "Which style?", DeciderId = _huda.Id, Context = context };

    private async Task DecideAsync(string words) => await _huda.DecisionRequests.DecideAsync(Answering((await DecisionAsync(), _task), words), Ct);

    /// <summary>Asks Huda to review the task and gives <paramref name="verdict" /> in <paramref name="words" />.</summary>
    private async Task AnswerReviewAsync(Verdict verdict, string words)
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_huda.Id] }] }, Ct);
        long deliverable = (await DetailAsync()).Review!.Deliverables[0].Id;
        await _huda.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = deliverable, Round = 1, Verdict = verdict, Comment = words }, Ct);
    }

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private async Task<IReadOnlyList<VerdictView>> VerdictsAsync() => (await DetailAsync()).Review!.Deliverables[0].Rounds[0].Verdicts;

    private async Task<DecisionRequestView> DecisionAsync() => Assert.Single((await DetailAsync()).DecisionRequests!);

    private async Task<int> FoundAsync(string text) => (await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = text }, Ct)).Tasks.Total;

    private async Task<InboxItemView> OnlyItemAsync(TestWorkspace.Member member) => Assert.Single(await ItemsAsync(member));

    private async Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member) =>
        (await Task.WhenAll(Enum.GetValues<InboxQueue>().Select(queue => _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)))).SelectMany(items => items).ToList();
}

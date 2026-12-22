using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The direction of mixed Arabic and English text in every place that shows rich text, and what is stored of it.</summary>
public sealed class TextDirectionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const char FIRST_STRONG_ISOLATE = '\u2068';
    private const char POP_ISOLATE = '\u2069';
    private const string MIXED = "React هي المكتبة التي نستخدمها\n\nأحمد joined the platform team";
    private const string MIXED_HTML = "<p dir=\"rtl\">React هي المكتبة التي نستخدمها</p>\n<p dir=\"ltr\">أحمد joined the platform team</p>\n";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _project;
    private long _task;

    private IProjectOverviewService Overview => _workspace.Server.Api<IProjectOverviewService>(_mona.Browser);

    private ICommentService Comments => _workspace.Server.Api<ICommentService>(_mona.Browser);

    private IStatusUpdateService Updates => _workspace.Server.Api<IStatusUpdateService>(_mona.Browser);

    private IStatusUpdateCommentService UpdateComments => _workspace.Server.Api<IStatusUpdateCommentService>(_mona.Browser);

    private IRecordedDecisionService Decisions => _workspace.Server.Api<IRecordedDecisionService>(_mona.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("منى Al-Saud", (art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("إطلاق Hasana", art);
        _task = await _mona.QuickAddAsync(_project, "مراجعة login page");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Every_place_with_rich_text_gives_each_part_its_own_direction_for_readers_of_both_languages(string code)
    {
        await _workspace.Server.Api<IPersonLanguageService>(_mona.Browser).SaveAsync(Language.Find(code)!, Ct);
        await _mona.DescribeAsync(_task, MIXED);
        await Overview.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = MIXED }, Ct);
        await Comments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = MIXED }, Ct);
        await Updates.PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week", CurrentProgress = MIXED, NextSteps = MIXED }, Ct);
        long decision = await Decisions.RecordAsync(new RecordDecisionForm { ProjectId = _project, What = "Ship", Why = MIXED, DeciderIds = [_mona.Id], DecidedOn = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime) }, Ct);

        RecordedDecisionView recorded = await Decisions.GetAsync(decision, Ct);
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(recorded);
        edit.Why = "Budget";
        await Decisions.EditAsync(edit, Ct);

        RecordedDecisionView edited = await Decisions.GetAsync(decision, Ct);
        StatusUpdateView update = (await Updates.GetStatusUpdatesAsync(_project, Ct)).Latest!;
        await UpdateComments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update.Summary.Id, Body = MIXED }, Ct);
        string[] shown =
        [
            (await _mona.Tasks.GetTaskAsync(_task, Ct)).DescriptionHtml,
            (await Overview.GetOverviewAsync(_project, Ct)).DescriptionHtml,
            Assert.Single(await Comments.GetCommentsAsync(_task, Ct)).BodyHtml,
            update.CurrentProgressHtml,
            update.NextStepsHtml,
            recorded.WhyHtml,
            await Decisions.GetWhyBeforeAsync(edited.History.Items[0].Id, Ct),
            Assert.Single((await UpdateComments.GetCommentsAsync([update.Summary.Id], Ct))[update.Summary.Id]).BodyHtml,
            await UpdateComments.PreviewCommentAsync(MIXED, Ct),
            await _mona.Tasks.PreviewDescriptionAsync(MIXED, Ct),
            await Overview.PreviewDescriptionAsync(MIXED, Ct),
            await Comments.PreviewCommentAsync(MIXED, Ct),
        ];

        Assert.All(shown, html => Assert.Equal(MIXED_HTML, html));
    }

    [Fact]
    public async Task What_is_edited_searched_and_sent_to_an_agent_holds_no_isolates()
    {
        await _mona.DescribeAsync(_task, MIXED);

        TaskDetail edited = await _mona.Tasks.GetTaskAsync(_task, Ct);
        SearchResults found = await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = "مراجعة login" }, Ct);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadAndChange)).AccessToken);
        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        AgentSearchResults searched = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "login" } });

        Assert.Equal(("مراجعة login page", MIXED), (edited.Name, edited.Description));
        Assert.Equal("مراجعة login page", Assert.Single(found.Tasks.Items).Name);
        Assert.Equal(("مراجعة login page", MIXED), (read.Name, read.Description));
        Assert.Equal("مراجعة login page", Assert.Single(searched.Tasks.Items).Name);
        foreach (object sent in new object[] { edited, found, read, searched })
            Assert.DoesNotContain(Strings(JsonSerializer.SerializeToElement(sent)), text => text.Contains(FIRST_STRONG_ISOLATE) || text.Contains(POP_ISOLATE));
    }

    /// <summary>Every text in <paramref name="sent" />, at any depth.</summary>
    private static IEnumerable<string> Strings(JsonElement sent) => sent.ValueKind switch
    {
        JsonValueKind.String => [sent.GetString()!],
        JsonValueKind.Array => sent.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => sent.EnumerateObject().SelectMany(property => Strings(property.Value)),
        _ => [],
    };
}

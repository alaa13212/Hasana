using Hasana.Application.Agents;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Forms;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often one person signed in, or their agent, sends the same Form.</summary>
public sealed class FormSendingLimitTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private HasanaSession Server => Cast.Workspace.Server;

    [Fact]
    public async Task The_61st_sending_of_a_form_within_an_hour_by_one_person_is_refused_and_makes_nothing()
    {
        long form = await Forms.OpenAsync();
        await SeedAsync((Cast.Omar, form), 58);
        Server.Clock.Advance(TimeSpan.FromMinutes(30));
        FormSubmission nameless = await Forms.AnswerAsync((Cast.Omar, form, string.Empty));
        await Assert.ThrowsAsync<AnswersRefusedException>(() => Forms.Of(Cast.Omar).SendAsync(nameless, Ct));

        await Forms.SendAsync((Cast.Omar, form, "Fifty-ninth"));
        await Forms.SendAsync((Cast.Omar, form, "Sixtieth"));
        await AssertTooOftenAsync(form);

        Assert.Equal(2, await CountTasksAsync());
        await Forms.SendAsync((Cast.Dina, form, "Of someone else"));
        await Forms.SendAsync((Cast.Omar, await Forms.OpenAsync(), "Through another form"));
        Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await Forms.SendAsync((Cast.Omar, form, "An hour later"));
    }

    [Fact]
    public async Task A_sending_counts_after_the_task_it_made_is_deleted_for_good()
    {
        long form = await Forms.OpenAsync();
        await SeedAsync((Cast.Omar, form), 59);
        long task = await Forms.SendAsync((Cast.Omar, form, "A banner"));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteDeleteAsync(Ct);

        await AssertTooOftenAsync(form);
    }

    [Fact]
    public async Task Two_sendings_at_once_cannot_both_take_the_last_place()
    {
        long form = await Forms.OpenAsync();
        await SeedAsync((Cast.Omar, form), 59);
        FormSubmission banner = await Forms.AnswerAsync((Cast.Omar, form, "A banner"));
        FormSubmission poster = await Forms.AnswerAsync((Cast.Omar, form, "A poster"));
        Refusal?[] outcomes = new Refusal?[2];

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects FOR UPDATE",
            async () => outcomes[0] = await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Omar).SendAsync(banner, Ct)),
            async () => outcomes[1] = await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Omar).SendAsync(poster, Ct)));

        Assert.Equal([null, Refusal.FormSentTooOften], outcomes.Order());
        Assert.Equal(1, await CountTasksAsync());
    }

    [Fact]
    public async Task Filling_a_form_in_on_a_task_is_neither_counted_nor_limited()
    {
        long store = await Cast.Workspace.CreateTeamAsync("Store");
        TestWorkspace.Member huda = await Cast.Workspace.AddPersonToAsync("Huda Karim", (store, TeamRole.Lead));
        long task = await huda.QuickAddAsync(await huda.CreateProjectAsync("Shop", store), "Poster for the window");
        long form = await Forms.OfferAsync("Banner request");
        await SeedAsync((huda, form), 60);

        await Forms.FillInAsync((huda, form, task));

        Assert.Equal(60, (await CountedFormsAsync()).Count);
    }

    [Fact]
    public async Task What_an_agent_sends_counts_as_sent_by_its_person()
    {
        long id = await Forms.OpenAsync();
        await SeedAsync((Cast.Omar, id), 59);
        await using McpClient agent = await Server.Agents.OpenMcpAsync((await Server.Agents.ConnectAsync(Cast.Omar.Browser)).AccessToken);
        AgentFormDetail form = await agent.ReadAsync<AgentFormDetail>("get_form", new { formId = id });
        object sending = new { form = new { key = form.Key, version = form.Version, answers = new[] { new { questionId = form.Questions[0].Id, text = "A banner" } } } };

        await agent.CallOkAsync("send_form", sending);

        await AssertTooOftenAsync(id);
        await agent.AssertRefusedAsync(Refusal.FormSentTooOften, ("send_form", McpClientCalls.Args(sending)));
        Assert.Equal(1, await CountTasksAsync());
    }

    [Fact]
    public async Task Counted_sendings_go_after_a_day_or_with_their_form()
    {
        long kept = await Forms.OpenAsync();
        long purged = await Forms.OpenAsync();
        await Forms.SendAsync((Cast.Omar, kept, "A banner"));
        await Forms.SendAsync((Cast.Omar, purged, "A poster"));
        await Forms.Of(Cast.Dina).DeleteFormAsync(purged, Ct);
        await Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = purged }, Ct);
        Assert.Equal([kept], await CountedFormsAsync());

        Server.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        Assert.Equal([kept], await CountedFormsAsync());
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        Assert.Empty(await CountedFormsAsync());
    }

    private Task AssertTooOftenAsync(long form) => TestWorkspace.AssertRefusedAsync(Refusal.FormSentTooOften, () => Forms.SendAsync((Cast.Omar, form, "One too many")));

    /// <summary>Records that the person sent the Form <paramref name="count" /> times just now.</summary>
    private async Task SeedAsync((TestWorkspace.Member Sender, long FormId) sent, int count)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.CountedSendings.AddRange(Enumerable.Range(0, count).Select(_ => new CountedSending { FormId = sent.FormId, PersonId = sent.Sender.Id, At = Server.Clock.GetUtcNow() }));
        await db.SaveChangesAsync(Ct);
    }

    private async Task<int> CountTasksAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.Tasks.CountAsync(Ct);
    }

    /// <summary>The ids of the Forms of the sendings kept.</summary>
    private async Task<List<long>> CountedFormsAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return await db.CountedSendings.Select(sending => sending.FormId).ToListAsync(Ct);
    }
}

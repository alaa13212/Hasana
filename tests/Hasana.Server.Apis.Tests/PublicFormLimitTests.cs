using System.Net;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Forms;
using Hasana.Server.Apis.Extensions;
using Hasana.Server.Apis.Forms;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>What keeps spam out of Public forms: the hidden question, the sum, and the limits by connection and by Form.</summary>
[Collection<OrganisationTests>]
public sealed class PublicFormLimitTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private const string FORWARDED_HEADER = "X-Forwarded-For";
    private const string VISITOR = "198.51.100.7";

    private static readonly TimeSpan SUM_LIFETIME = TimeSpan.FromMinutes(10);

    private HasanaSession Server => Cast.Workspace.Server;

    [Fact]
    public async Task A_sending_that_fills_in_the_hidden_question_is_refused()
    {
        PublicFormSubmission filled = await FillAsync(await OpenKeyAsync());
        filled.HiddenAnswer = "Cheap watches";

        await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => SendFilledAsync(filled));

        Assert.Empty(await TaskIdsAsync());
    }

    [Fact]
    public async Task A_sending_without_the_right_answer_to_a_sum_of_Hasanas_is_refused()
    {
        PublicFormSubmission filled = await FillAsync(await OpenKeyAsync());
        SumAnswer right = await SolveAsync();

        foreach (SumAnswer? wrong in new[] { null, right with { Number = right.Number + 1 }, right with { Seal = "made up" }, new SumAnswer(null!, right.Number) })
        {
            filled.Sum = wrong;
            await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => Outside.SendPublicFormAsync(filled, Ct));
        }

        filled.Sum = right;
        Server.Clock.Advance(SUM_LIFETIME);
        await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => Outside.SendPublicFormAsync(filled, Ct));
        Assert.Empty(await TaskIdsAsync());
    }

    [Fact]
    public async Task The_answer_to_a_sum_is_used_once_even_by_two_sendings_at_the_same_moment()
    {
        PublicFormSubmission filled = await FillAsync(await OpenKeyAsync());
        filled.Sum = await SolveAsync();

        Refusal?[] outcomes = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => TestWorkspace.OutcomeAsync(() => Outside.SendPublicFormAsync(filled, Ct))));

        Assert.Equal([null, Refusal.SendingNotChecked, Refusal.SendingNotChecked, Refusal.SendingNotChecked], outcomes.Order());
        Assert.Single(await TaskIdsAsync());
    }

    [Fact]
    public async Task The_21st_request_within_an_hour_from_one_connection_over_all_forms_is_refused()
    {
        long first = await OpenToAnyoneAsync();
        long second = await OpenToAnyoneAsync();
        await SeedSendingsAsync(OutsideSending.MAX_PER_CONNECTION - 2);
        Server.Clock.Advance(TimeSpan.FromMinutes(30));
        PublicFormSubmission nameless = await FillAsync(await Forms.KeyAsync(first));
        nameless.Contact = null;
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingName, () => SendFilledAsync(nameless));

        await SendAsync(first);
        await SendAsync(second);
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFromConnection, () => SendAsync(first));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFromConnection, () => SendAsync(second));

        IPAddress limited = Server.VisitorAddress;
        Server.VisitorAddress = IPAddress.Parse(VISITOR);
        await SendAsync(first);
        Server.VisitorAddress = limited;
        Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await SendAsync(second);
    }

    [Fact]
    public async Task Every_address_of_one_IPv6_connection_counts_as_that_connection()
    {
        long id = await OpenToAnyoneAsync();
        Server.VisitorAddress = IPAddress.Parse("2001:db8:1:2::1");
        await SeedSendingsAsync(OutsideSending.MAX_PER_CONNECTION - 1);
        await SendAsync(id);

        Server.VisitorAddress = IPAddress.Parse("2001:db8:1:2:ffff::9");
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFromConnection, () => SendAsync(id));
        Server.VisitorAddress = IPAddress.Parse("2001:db8:1:3::1");
        await SendAsync(id);
    }

    [Fact]
    public async Task The_201st_request_of_a_day_is_refused_and_the_lead_and_Dispatchers_are_told_once_that_day()
    {
        long id = await OpenToAnyoneAsync();
        long other = await OpenToAnyoneAsync();
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS - 1);
        PublicFormSubmission late = await FillAsync(await Forms.KeyAsync(id));

        await SendAsync(id);
        await TestWorkspace.AssertRefusedAsync(Refusal.FormFullToday, () => SendFilledAsync(late));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormFullToday, () => SendFilledAsync(late));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormFullToday, async () => await Outside.GetPublicFormAsync(late.Answers.Key, Ct));
        await SendAsync(other);

        foreach (TestWorkspace.Member told in new[] { Cast.Sami, Cast.Dina })
        {
            InboxItemView item = Assert.Single(await Server.Api<IInboxService>(told.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.FormFullToday);
            Assert.Equal(("The form \u2068Banner request\u2069 has taken its last request from outside for today", Cast.ProjectId, "Banner request", ActorKind.Outside),
                (item.Text, item.ProjectId, item.Subject, item.Actor.Kind));
        }

        foreach (TestWorkspace.Member untold in new[] { Cast.Lina, Cast.Mona })
            Assert.Equal(0, await Cast.Workspace.ToldAsync(untold, NoticeKind.FormFullToday));

        Server.Clock.Advance(TimeSpan.FromDays(1));
        await SendAsync(id);
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS - 1);
        await SendAsync(id);
        Assert.Equal(2, await Cast.Workspace.ToldAsync(Cast.Dina, NoticeKind.FormFullToday));
    }

    [Fact]
    public async Task The_notice_of_a_full_form_is_away_while_the_form_is_deleted()
    {
        long id = await OpenToAnyoneAsync();
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS - 1);
        await SendAsync(id);
        IInboxService inbox = Server.Api<IInboxService>(Cast.Dina.Browser);

        await Forms.Of(Cast.Dina).DeleteFormAsync(id, Ct);
        Assert.DoesNotContain(await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.FormFullToday);
        await Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = id }, Ct);

        Assert.Contains(await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct), item => item.Kind == NoticeKind.FormFullToday);
    }

    [Fact]
    public async Task The_nearest_lead_above_is_told_of_a_full_form_when_the_team_has_neither_lead_nor_Dispatcher()
    {
        long id = await OpenToAnyoneAsync();
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS - 1);
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.TeamMemberships.Where(membership => membership.TeamId == Cast.ArtId && membership.Role != TeamRole.Member).ExecuteDeleteAsync(Ct);

        await SendAsync(id);

        Assert.Equal((1, 0), (await Cast.Workspace.ToldAsync(Cast.Lina, NoticeKind.FormFullToday), await Cast.Workspace.ToldAsync(Cast.Dina, NoticeKind.FormFullToday)));
    }

    [Fact]
    public async Task People_signed_in_are_never_stopped_or_checked()
    {
        long id = await OpenToAnyoneAsync();
        PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id));
        await SeedSendingsAsync(OutsideSending.MAX_PER_CONNECTION);
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS);
        await ReadTooMuchAsync();
        IPublicFormService signedIn = Server.Api<IPublicFormService>(Cast.Omar.Browser);

        Assert.Equal("Banner request", (await signedIn.GetPublicFormAsync(filled.Answers.Key, Ct)).Form.Name);
        await signedIn.GetSumAsync(Ct);
        filled.HiddenAnswer = "typed";
        await signedIn.SendPublicFormAsync(filled, Ct);
        await Forms.SendAsync((Cast.Omar, id, "Another"));

        Assert.Equal(2, (await TaskIdsAsync()).Count);
    }

    [Fact]
    public async Task Two_requests_at_once_cannot_both_take_the_last_place_of_a_connection()
    {
        long[] ids = [await OpenToAnyoneAsync(), await OpenToAnyoneAsync(projectId: await Cast.Mona.CreateProjectAsync("Autumn release", Cast.ArtId))];
        await SeedSendingsAsync(OutsideSending.MAX_PER_CONNECTION - 1);

        Assert.Equal([null, Refusal.TooManyFromConnection], await SendAtOnceAsync(ids));
    }

    [Fact]
    public async Task Two_requests_at_once_cannot_both_take_the_last_place_of_a_form()
    {
        long id = await OpenToAnyoneAsync();
        await SeedDayAsync(id, OutsideDay.MAX_REQUESTS - 1);

        Assert.Equal([null, Refusal.FormFullToday], await SendAtOnceAsync([id, id]));

        Assert.Equal(1, await Cast.Workspace.ToldAsync(Cast.Dina, NoticeKind.FormFullToday));
    }

    [Fact]
    public async Task One_connection_reads_forms_and_asks_for_sums_only_so_often()
    {
        Guid key = await OpenKeyAsync();

        await ReadTooMuchAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFromConnection, () => Outside.GetPublicFormAsync(key, Ct));
        Server.VisitorAddress = IPAddress.Parse(VISITOR);
        await Outside.GetPublicFormAsync(key, Ct);
    }

    [Fact]
    public async Task The_address_of_a_connection_is_kept_for_one_day()
    {
        await SendAsync(await OpenToAnyoneAsync());
        Server.Clock.Advance(OutsideSending.KEPT_FOR - TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        Assert.Equal((1, 0), await CountKeptAsync());

        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        Assert.Equal((0, 0), await CountKeptAsync());
    }

    [Fact]
    public async Task A_used_sum_cannot_be_used_again_on_a_server_whose_clock_is_behind()
    {
        PublicFormSubmission filled = await FillAsync(await OpenKeyAsync());
        filled.Sum = await SolveAsync();
        await Outside.SendPublicFormAsync(filled, Ct);
        HasanaSession behind = Cast.Workspace.AddServer();
        behind.Clock.Advance(Server.Clock.GetUtcNow() - behind.Clock.GetUtcNow());

        Server.Clock.Advance(SUM_LIFETIME + UsedSum.KEPT_PAST_EXPIRY - TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        await TestWorkspace.AssertRefusedAsync(Refusal.SendingNotChecked, () => behind.Api<IPublicFormService>().SendPublicFormAsync(filled, Ct));
        Assert.Equal((1, 1), await CountKeptAsync());

        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await Server.RunCheckAsync<OldSendingWorker>();
        Assert.Equal((1, 0), await CountKeptAsync());
    }

    [Theory]
    [InlineData(null, "10.9.0.1", "203.0.113.5", "10.9.0.1")]
    [InlineData("10.9.0.1", "10.9.0.1", VISITOR, VISITOR)]
    [InlineData("10.8.0.0/16, 10.9.0.0/16", "10.9.0.1", "192.0.2.1, 198.51.100.7, 10.8.0.4", VISITOR)]
    [InlineData("10.9.0.1", "10.7.0.1", VISITOR, "10.7.0.1")]
    [InlineData("10.9.0.1", "10.9.0.1", "no-address", "10.9.0.1")]
    public async Task A_forwarded_address_counts_only_from_a_trusted_proxy_and_no_address_is_logged(string? trusted, string from, string forwarded, string counted)
    {
        PublicFormSubmission filled = await FillAsync(await OpenKeyAsync());
        using ServerLog log = new(LogLevel.Trace);
        HasanaSession server = Cast.Workspace.AddServer(TrustingAndLogging(trusted, log));
        server.VisitorAddress = IPAddress.Parse(from);
        using HttpClient visitor = server.CreateClient();
        visitor.DefaultRequestHeaders.Add(FORWARDED_HEADER, forwarded);
        using IServiceScope scope = TestApiClientFactory.CreateScope(visitor);
        IPublicFormService outside = scope.ServiceProvider.GetRequiredService<IPublicFormService>();

        filled.Sum = await (await outside.GetSumAsync(Ct)).SolveAsync();
        await outside.SendPublicFormAsync(filled, Ct);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal(counted, (await db.OutsideSendings.SingleAsync(Ct)).Connection);
        Assert.True(log.Has("SendPublicForm"));
        Assert.All(forwarded.Split(", ").Append(from), address => Assert.False(log.Has(address), $"{address} is in the log."));
    }

    [Theory]
    [InlineData("proxy")]
    [InlineData("10.0.0.5, 10.0.0.0/99")]
    public async Task A_trusted_proxy_that_is_no_address_or_range_stops_the_start_and_is_named(string trusted)
    {
        await using HasanaServer server = new(Server.Database, builder => builder.UseSetting(TrustedProxyExtensions.KEY, trusted));

        Assert.Contains($"not {trusted.Split(", ")[^1]}.", Assert.Throws<InvalidOperationException>(() => server.Services).Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("10.9.0.1")]
    public async Task Trusting_the_forwarded_address_of_anyone_stops_the_start(string? trusted)
    {
        await using HasanaServer server = new(Server.Database, builder =>
        {
            builder.UseSetting(TrustedProxyExtensions.KEY, trusted);
            builder.UseSetting(TrustedProxyExtensions.TRUST_ANYONE_KEY, "true");
        });

        Assert.Contains("ASPNETCORE_FORWARDEDHEADERS_ENABLED", Assert.Throws<InvalidOperationException>(() => server.Services).Message);
    }

    /// <summary>Has a server believe the proxies <paramref name="trusted" /> names and write everything it logs to <paramref name="log" />.</summary>
    private static Action<IWebHostBuilder> TrustingAndLogging(string? trusted, ServerLog log) => builder =>
    {
        HasanaServer.WebOnly(builder);
        builder.UseSetting(TrustedProxyExtensions.KEY, trusted);
        builder.UseSetting("Logging:LogLevel:Default", nameof(LogLevel.Trace));
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", nameof(LogLevel.Trace));
        builder.UseSetting($"Logging:{typeof(ServerLog).FullName}:LogLevel:Default", nameof(LogLevel.Trace));
        builder.ConfigureLogging(logging => logging.AddProvider(log));
    };

    private async Task<Guid> OpenKeyAsync() => await Forms.KeyAsync(await OpenToAnyoneAsync());

    /// <summary>Sends the two Forms at the same moment, each with its answers and sum ready; what they were refused for.</summary>
    private async Task<IEnumerable<Refusal?>> SendAtOnceAsync(long[] formIds)
    {
        List<PublicFormSubmission> ready = new();
        foreach (long id in formIds)
        {
            PublicFormSubmission filled = await FillAsync(await Forms.KeyAsync(id));
            filled.Sum = await SolveAsync();
            ready.Add(filled);
        }

        Refusal?[] outcomes = new Refusal?[ready.Count];
        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects FOR UPDATE",
            ready.Select<PublicFormSubmission, Func<Task>>((filled, place) => async () => outcomes[place] = await TestWorkspace.OutcomeAsync(() => Outside.SendPublicFormAsync(filled, Ct))).ToArray());
        return outcomes.Order();
    }

    /// <summary>Asks for sums until the visitor's connection is refused one.</summary>
    private async Task ReadTooMuchAsync()
    {
        int reads = 0;
        while (await TestWorkspace.OutcomeAsync(() => Outside.GetSumAsync(Ct)) is null)
            Assert.True(++reads <= 2 * HttpVisitorConnection.MAX_READS, "Nothing limits the reads.");
    }

    /// <summary>Records <paramref name="count" /> requests sent just now from the visitor's connection.</summary>
    private async Task SeedSendingsAsync(int count)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.OutsideSendings.AddRange(Enumerable.Range(0, count).Select(_ => new OutsideSending { Connection = Server.VisitorAddress.OfConnection().ToString(), At = Server.Clock.GetUtcNow() }));
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Records <paramref name="count" /> requests from outside through the Form today.</summary>
    private async Task SeedDayAsync(long formId, int count)
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await db.OutsideDays.Where(day => day.FormId == formId).ExecuteDeleteAsync(Ct);
        db.OutsideDays.Add(new OutsideDay { FormId = formId, Day = DateOnly.FromDateTime(Server.Clock.GetUtcNow().UtcDateTime), Requests = count });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>How many sendings and used sums are kept.</summary>
    private async Task<(int Sendings, int Sums)> CountKeptAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        return (await db.OutsideSendings.CountAsync(Ct), await db.UsedSums.CountAsync(Ct));
    }
}

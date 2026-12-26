using Hasana.Application.Import;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which person an Asana user is to an import once that person's email changed in Hasana.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaChangedEmailImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string EARLIER = "noura@alnoor.example";
    private const string LATER = "noura.salem@alnoor.example";

    private const string NOURAS_TASK = """[{"gid":"2001","name":"Build the hero","assignee":{"gid":"601","name":"Noura"},"num_subtasks":0}]""";

    private IAsanaMappingService Mapping => Workspace.Server.Api<IAsanaMappingService>(Workspace.Admin.Browser);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_person_a_trial_made_gets_the_tasks_of_the_bulk_import_also_when_somebody_has_their_earlier_email(bool isReassigned)
    {
        Crawl.Staff([("601", "Noura", EARLIER)]);
        Crawl.Fill("1001", NOURAS_TASK);
        await Crawl.CrawlAsync();
        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        await Crawl.UntilLoadedAsync();
        long noura = await AssigneeAsync();
        await Crawl.Load.RemoveTrialAsync(Ct);
        await ChangeEmailAsync(noura);
        if (isReassigned)
            await AddAsync(EARLIER);

        await Crawl.LoadEverythingAsync();

        Assert.Equal(noura, await AssigneeAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(isReassigned ? 1 : 0, await db.People.CountAsync(person => person.Email == EARLIER, Ct));
    }

    [Fact]
    public async Task A_person_a_crawl_found_by_email_owns_their_project_and_joins_in_the_People_table_after_their_email_changed()
    {
        TestWorkspace.Member noura = await Workspace.AddPersonToAsync("Noura", (await ArtAsync(), TeamRole.Member));
        Crawl.Staff([("601", "Noura", noura.Email)]);
        Crawl.Describe("1001", """{"owner":{"gid":"601","name":"Noura"}}""");
        await Crawl.CrawlAsync();
        await ChangeEmailAsync(noura.Id);

        AsanaUserRow row = await RowAsync("Noura");
        Assert.Equal((noura.Id, null, false), (row.Joins?.Id, row.Arrival, row.CanChoose));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUserArrivalFixed,
            () => Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = row.UserId, Arrival = PersonArrival.Deactivated }, Ct));
        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(noura.Id, await db.Projects.Where(project => project.Name == SPRING).Select(project => project.OwnerId).SingleAsync(Ct));
    }

    [Fact]
    public async Task Another_user_whom_Asana_gives_the_earlier_email_is_a_new_person_and_the_first_keeps_theirs()
    {
        TestWorkspace.Member noura = await Workspace.AddPersonAsync("Noura");
        Crawl.Staff([("601", "Noura", noura.Email)]);
        await Crawl.CrawlAsync();
        await ChangeEmailAsync(noura.Id);

        Crawl.Staff([("601", "Noura", LATER), ("602", "Salem", noura.Email)]);
        await Crawl.CrawlAgainAsync();

        Assert.Equal((LATER, noura.Id), Joined(await RowAsync("Noura")));
        Assert.Equal((noura.Email, null), Joined(await RowAsync("Salem")));
    }

    [Fact]
    public async Task Another_user_whom_Asana_gives_the_email_a_person_still_has_joins_that_person_also_after_a_trial()
    {
        Crawl.Staff([("601", "Noura", EARLIER)]);
        Crawl.Fill("1001", NOURAS_TASK);
        await Crawl.CrawlAsync();
        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        await Crawl.UntilLoadedAsync();
        long made = await AssigneeAsync();

        Crawl.Staff([("601", "Noura", LATER), ("602", "Salem", EARLIER)]);
        await Crawl.CrawlAgainAsync();

        Assert.Equal((LATER, null), Joined(await RowAsync("Noura")));
        Assert.Equal((EARLIER, made), Joined(await RowAsync("Salem")));
    }

    private static (string? Email, long? PersonId) Joined(AsanaUserRow row) => (row.Email, row.Joins?.Id);

    private async Task<AsanaUserRow> RowAsync(string name) => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users.Single(user => user.Name == name);

    private async Task<long> AssigneeAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return (await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.AssigneeId).SingleAsync(Ct))!.Value;
    }

    private async Task<long> ArtAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == "Art").Select(team => team.Id).SingleAsync(Ct);
    }

    /// <summary>Gives the person with <paramref name="personId" /> the later email, as a sign-in through the provider does.</summary>
    private async Task ChangeEmailAsync(long personId)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.People.Where(person => person.Id == personId).ExecuteUpdateAsync(set => set.SetProperty(person => person.Email, LATER), Ct);
    }

    private async Task AddAsync(string email)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        db.People.Add(new Person { Name = "Salem", Email = email, CreatedAt = HasanaServer.START });
        await db.SaveChangesAsync(Ct);
    }
}

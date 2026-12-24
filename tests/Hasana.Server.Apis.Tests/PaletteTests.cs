using Hasana.Application.Palette;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SavedSearches;
using Hasana.Application.Search;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class PaletteTests(PostgresContainer postgres) : NamedItemTestsBase(postgres)
{
    [Fact]
    public async Task Typed_words_find_every_kind_by_name_with_what_tells_each_apart_and_none_of_what_the_person_may_not_read()
    {
        OrionItems orion = await CreateOrionAsync();

        IReadOnlyList<PaletteItem> found = await FindAsync(Omar, "orion");

        Assert.Equal(
        [
            new PaletteItem { Kind = PaletteKind.Project, Id = orion.Project, Name = "Orion film", Place = "Art" },
            new PaletteItem { Kind = PaletteKind.Team, Id = orion.Team, Name = "Orion crew" },
            new PaletteItem { Kind = PaletteKind.Person, Id = orion.Person.Id, Name = "Orion Nasser", Place = orion.Person.Email },
            new PaletteItem { Kind = PaletteKind.Task, Id = orion.Task, Name = "Orion poster", Place = "Spring release", ProjectId = Public },
            new PaletteItem { Kind = PaletteKind.Portfolio, Id = orion.Portfolio, Name = "Orion launches", Place = "Art" },
        ], found);
        Assert.Contains(orion.Secret, (await FindAsync(Mona, "orion")).Select(item => item.Id));
    }

    [Fact]
    public async Task A_task_is_found_by_its_name_alone()
    {
        long task = await Mona.QuickAddAsync(Public, "Poster");
        await Mona.DescribeAsync(task, "For orion");

        Assert.Empty(await FindAsync(Omar, "orion"));
        Assert.Empty(await FindAsync(Omar, "#"));
    }

    [Fact]
    public async Task The_best_match_comes_first_a_pinned_project_before_its_equals_and_closed_work_last()
    {
        long later = await Mona.CreateProjectAsync("Film Orion", Art);
        long first = await Mona.CreateProjectAsync("Orion alpha", Art);
        long pinned = await Mona.CreateProjectAsync("Orion beta", Art);
        long whole = await Mona.CreateProjectAsync("Orion", Art);
        long archived = await Mona.CreateProjectAsync("Orion archived", Art);
        await Omar.Projects.PinProjectAsync(pinned, Ct);
        await Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        long done = await Mona.QuickAddAsync(Public, "Orion");
        long open = await Mona.QuickAddAsync(Public, "Film for orion");
        await Workspace.SetStatusDirectlyAsync(done, WorkStatus.Done);

        IReadOnlyList<PaletteItem> found = await FindAsync(Omar, "orion");

        Assert.Equal([(whole, false), (pinned, false), (first, false), (later, false), (archived, true)], found.Where(item => item.Kind == PaletteKind.Project).Select(item => (item.Id, item.IsClosed)));
        Assert.Equal([(open, false), (done, true)], found.Where(item => item.Kind == PaletteKind.Task).Select(item => (item.Id, item.IsClosed)));
        Assert.Equal([whole, first, pinned, later, archived], (await FindAsync(Mona, "orion")).Where(item => item.Kind == PaletteKind.Project).Select(item => item.Id));
    }

    [Fact]
    public async Task Deactivated_people_are_not_found()
    {
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Orion Nasser");
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        Assert.Empty(await FindAsync(Mona, "orion"));
    }

    [Fact]
    public async Task Without_words_it_names_what_was_opened_last_in_that_order_and_leaves_out_what_may_no_longer_be_read()
    {
        long task = await Mona.QuickAddAsync(Public, "Poster");
        long secret = await Mona.QuickAddAsync(Private, "Budget");
        MentionLink[] opened =
            [new(MentionKind.Project, Private), new(MentionKind.Task, task), new(MentionKind.Task, secret), new(MentionKind.Project, Public), new(MentionKind.Task, TestWorkspace.UNKNOWN_ID), new(MentionKind.Person, Mona.Id)];

        Assert.Equal([(PaletteKind.Task, "Poster"), (PaletteKind.Project, "Spring release")], await RecentAsync(Omar, opened));
        Assert.Equal([(PaletteKind.Project, "Secret plans"), (PaletteKind.Task, "Poster"), (PaletteKind.Task, "Budget"), (PaletteKind.Project, "Spring release")], await RecentAsync(Mona, opened));
    }

    [Fact]
    public async Task Without_words_it_lists_the_Intakes_of_the_persons_own_teams_and_their_own_saved_searches()
    {
        await using (HasanaDbContext db = Workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = Art, PersonId = Omar.Id, Role = TeamRole.Guest });
            await db.SaveChangesAsync(Ct);
        }

        long saved = await Workspace.Server.Api<ISavedSearchService>(Omar.Browser).SaveSearchAsync(new NewSavedSearchForm { Name = "Posters", Content = new SavedSearchContent { Text = "poster" } }, Ct);

        Assert.Equal(
        [
            new PaletteItem { Kind = PaletteKind.Intake, Id = Engineering, Name = "Engineering" },
            new PaletteItem { Kind = PaletteKind.SavedSearch, Id = saved, Name = "Posters" },
        ], await FindAsync(Omar, string.Empty));
        Assert.Equal([(PaletteKind.Intake, Art)], (await FindAsync(Mona, " ")).Select(item => (item.Kind, item.Id)));
    }

    [Fact]
    public async Task A_kind_shows_its_first_few_and_the_number_of_queries_stays_the_same_as_the_workspace_grows()
    {
        await Mona.QuickAddAsync(Public, "Orion step 0");
        int few = await Queries.OfAsync(() => FindAsync(Omar, "orion"));
        for (int number = 1; number <= PaletteForm.MAX_COUNT + 2; number++)
            await Mona.QuickAddAsync(Public, $"Orion step {number}");

        IReadOnlyList<PaletteItem> found = [];
        int many = await Queries.OfAsync(async () => found = await FindAsync(Omar, "orion"));

        Assert.Equal(PaletteForm.MAX_COUNT, found.Count);
        Assert.Equal(few, many);
    }

    [Fact]
    public async Task Words_too_long_to_search_for_are_refused() =>
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => FindAsync(Omar, new string('w', SearchForm.MAX_TEXT_LENGTH + 1)));

    private Task<IReadOnlyList<PaletteItem>> FindAsync(TestWorkspace.Member member, string text) => FindAsync(member, new PaletteForm { Text = text });

    private Task<IReadOnlyList<PaletteItem>> FindAsync(TestWorkspace.Member member, PaletteForm form) => Workspace.Server.Api<IPaletteService>(member.Browser).FindAsync(form, Ct);

    private async Task<IEnumerable<(PaletteKind Kind, string Name)>> RecentAsync(TestWorkspace.Member member, IReadOnlyList<MentionLink> opened) =>
        (await FindAsync(member, new PaletteForm { Recent = opened })).Where(item => item.Kind is PaletteKind.Task or PaletteKind.Project).Select(item => (item.Kind, item.Name));
}

using Hasana.Application.Comments;
using Hasana.Application.Mentions;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class MentionSuggestTests(PostgresContainer postgres) : NamedItemTestsBase(postgres)
{
    [Fact]
    public async Task One_list_holds_every_kind_with_what_tells_each_apart_and_none_of_what_the_writer_may_not_read()
    {
        OrionItems orion = await CreateOrionAsync();

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(Omar, "orion");

        Assert.Equal(new MentionLink(MentionKind.Person, orion.Person.Id), found[0].Link);
        Assert.Equal(["Art"], found[0].Places);
        MentionLink[] expected = [new(MentionKind.Person, orion.Person.Id), new(MentionKind.Team, orion.Team), new(MentionKind.Project, orion.Project), new(MentionKind.Portfolio, orion.Portfolio), new(MentionKind.Task, orion.Task)];
        Assert.Equal(expected.ToHashSet(), found.Select(item => item.Link).ToHashSet());
        Assert.Equal(["Spring release"], found.Single(item => item.Link.Kind == MentionKind.Task).Places);
        Assert.Contains(new MentionLink(MentionKind.Task, orion.Secret), (await SuggestAsync(Mona, "orion secret")).Select(item => item.Link));
    }

    [Fact]
    public async Task A_deactivated_person_and_an_archived_project_are_never_listed()
    {
        TestWorkspace.Member gone = await Workspace.AddPersonAsync("Orion Nasser");
        long archived = await Mona.CreateProjectAsync("Orion film", Art);
        long task = await Mona.QuickAddAsync(Public, "Plan");
        await CommentAsync(Mona, new NewCommentForm { TaskId = task, Body = $"[](hasana:person/{gone.Id}) [](hasana:project/{archived})" });
        await Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        Assert.Empty(await SuggestAsync(Mona, "orion"));
        Assert.Empty(await SuggestAsync(Mona, string.Empty));
    }

    [Theory]
    [InlineData("{0}")]
    [InlineData("#{0}")]
    [InlineData(" #{0} ")]
    public async Task A_tasks_number_finds_it_first_though_it_is_closed(string typed)
    {
        long task = await Mona.QuickAddAsync(Public, "Fix the sign-in");
        await Mona.QuickAddAsync(Public, $"Follow up on {task}");
        await Workspace.SetStatusDirectlyAsync(task, WorkStatus.Done);

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(Omar, string.Format(typed, task));

        Assert.Equal(("Fix the sign-in", true), (found[0].Name, found[0].IsClosed));
        Assert.Equal(2, found.Count(item => item.Link.Kind == MentionKind.Task));
    }

    [Fact]
    public async Task A_number_of_a_task_the_writer_may_not_read_finds_nothing_and_Arabic_digits_count()
    {
        long secret = await Mona.QuickAddAsync(Private, "Hidden");
        string arabic = string.Concat(secret.ToString().Select(digit => (char)('٠' + digit - '0')));

        Assert.Empty(await SuggestAsync(Omar, $"#{secret}"));
        Assert.Equal("Hidden", (await SuggestAsync(Mona, arabic))[0].Name);
    }

    [Fact]
    public async Task The_best_match_leads_then_people_then_this_projects_tasks_and_closed_tasks_come_last()
    {
        long other = await Mona.CreateProjectAsync("Autumn release", Art);
        await Mona.QuickAddAsync(other, "Nova banner");
        await Mona.QuickAddAsync(Public, "Nova cards");
        long closed = await Mona.QuickAddAsync(Public, "Nova");
        await Workspace.SetStatusDirectlyAsync(closed, WorkStatus.Done);
        await Mona.QuickAddAsync(Public, "The nova board");
        await Workspace.CreateTeamAsync("Nova");
        await Workspace.AddPersonAsync("Nova Zaki");

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(Mona, new MentionSuggestForm { Text = "nova", ProjectId = Public });

        Assert.Equal(["Nova", "Nova Zaki", "Nova cards", "Nova banner", "The nova board", "Nova"], found.Select(item => item.Name));
        Assert.Equal((MentionKind.Team, MentionKind.Task, true), (found[0].Link.Kind, found[^1].Link.Kind, found[^1].IsClosed));
    }

    [Theory]
    [InlineData("المشاريع الكبرى", "مشاريع")]
    [InlineData("مشاريع كبرى", "المشاريع")]
    [InlineData("خطة ٢٠٢٧", "2027")]
    public async Task Arabic_spellings_match_every_kind_as_in_search(string name, string typed)
    {
        await Workspace.AddPersonAsync(name);
        await Workspace.CreateTeamAsync(name);
        await Mona.CreateProjectAsync(name, Art);
        await PortfoliosOf(Mona).CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = Art }, Ct);
        await Mona.QuickAddAsync(Public, name);

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(Omar, typed);

        Assert.Equal([MentionKind.Person, MentionKind.Task, MentionKind.Team, MentionKind.Project, MentionKind.Portfolio], found.Select(item => item.Link.Kind).Order());
    }

    [Fact]
    public async Task Before_typing_come_the_people_on_the_task_then_those_the_writer_mentioned_last_each_once_and_not_the_writer()
    {
        TestWorkspace.Member sara = await Workspace.AddPersonToAsync("Sara Nasser", (Art, TeamRole.Member));
        TestWorkspace.Member lina = await Workspace.AddPersonAsync("Lina Karim");
        long earlier = await Mona.QuickAddAsync(Public, "Earlier");
        long task = await Mona.QuickAddAsync(Public, "Now");
        await Mona.AssignAsync(task, sara.Id);
        await Omar.Followers.FollowTaskAsync(task, Ct);
        await CommentAsync(Mona, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:person/{lina.Id})" });
        await CommentAsync(Mona, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:team/{Art}) [](hasana:person/{sara.Id})" });
        await CommentAsync(Omar, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:project/{Public})" });

        Assert.Equal(["Sara Nasser", "Omar Haddad", "Art", "Lina Karim"], (await SuggestAsync(Mona, new MentionSuggestForm { TaskId = task })).Select(item => item.Name));
        Assert.Equal(["Lina Karim", "Sara Nasser", "Art"], (await SuggestAsync(Mona, " ")).Select(item => item.Name).OrderByDescending(name => name == "Lina Karim").ThenByDescending(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Only_a_person_who_cannot_read_the_task_is_marked_as_let_in_and_the_posted_Mention_lets_them_in()
    {
        TestWorkspace.Member sara = await Workspace.AddPersonToAsync("Sara Haddad", (Art, TeamRole.Member));
        long secret = await Mona.QuickAddAsync(Private, "Hidden");
        long open = await Mona.QuickAddAsync(Public, "Open");

        Assert.Equal([("Omar Haddad", true), ("Sara Haddad", false)], await LetInAsync(secret));
        Assert.All(await LetInAsync(open), item => Assert.False(item.IsLetIn));
        Assert.All(await SuggestAsync(Mona, "haddad"), item => Assert.False(item.IsLetIn));

        await CommentAsync(Mona, new NewCommentForm { TaskId = secret, Body = $"[](hasana:person/{Omar.Id}) [](hasana:person/{sara.Id})" });

        Assert.Equal(secret, (await Omar.Tasks.GetTaskAsync(secret, Ct)).Id);
        Assert.All(await LetInAsync(secret), item => Assert.False(item.IsLetIn));
    }

    [Fact]
    public async Task Suggesting_many_people_on_a_private_task_reads_as_often_as_suggesting_one()
    {
        long secret = await Mona.QuickAddAsync(Private, "Hidden");
        await LetInAsync(secret);

        int one = await Queries.OfAsync(() => LetInAsync(secret));
        for (int number = 0; number < 5; number++)
            await Workspace.AddPersonToAsync($"Sara Haddad {number}", (Art, number % 2 == 0 ? TeamRole.Member : TeamRole.Guest));

        int many = await Queries.OfAsync(() => LetInAsync(secret));

        Assert.Equal(one, many);
        Assert.Equal(["Omar Haddad", "Sara Haddad 1", "Sara Haddad 3"], (await LetInAsync(secret)).Where(item => item.IsLetIn).Select(item => item.Name));
    }

    [Fact]
    public async Task A_task_the_writer_may_not_read_adds_nobody_and_says_nothing_of_who_reads_it()
    {
        long secret = await Mona.QuickAddAsync(Private, "Hidden");

        Assert.Empty(await SuggestAsync(Omar, new MentionSuggestForm { TaskId = secret }));
        Assert.All(await SuggestAsync(Omar, new MentionSuggestForm { Text = "mona", TaskId = secret }), item => Assert.False(item.IsLetIn));
    }

    [Fact]
    public async Task A_task_read_only_by_following_it_does_not_name_its_private_project()
    {
        long secret = await Mona.QuickAddAsync(Private, "Hidden");
        await CommentAsync(Mona, new NewCommentForm { TaskId = secret, Body = $"[](hasana:person/{Omar.Id})" });

        Assert.Empty(Assert.Single(await SuggestAsync(Omar, "hidden")).Places);
    }

    [Fact]
    public async Task Words_longer_than_a_search_are_refused_and_signs_alone_find_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => SuggestAsync(Mona, new string('a', SearchForm.MAX_TEXT_LENGTH + 1)));
        Assert.Empty(await SuggestAsync(Mona, "%"));
    }

    [Fact]
    public async Task An_item_is_found_by_its_address_with_the_page_that_shows_it_only_for_who_may_read_it()
    {
        long task = await Mona.QuickAddAsync(Private, "Hidden");
        long portfolio = await PortfoliosOf(Mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = Art, Visibility = ItemVisibility.Private }, Ct);

        Assert.Equal(("Hidden", $"/projects/{Private}?task={task}"), await FoundAsync(Mona, new MentionLink(MentionKind.Task, task)));
        Assert.Equal(("Secret plans", $"/projects/{Private}"), await FoundAsync(Mona, new MentionLink(MentionKind.Project, Private)));
        Assert.Equal(("Board", $"/portfolios/{portfolio}"), await FoundAsync(Mona, new MentionLink(MentionKind.Portfolio, portfolio)));
        Assert.Equal(("Art", $"/teams/{Art}"), await FoundAsync(Omar, new MentionLink(MentionKind.Team, Art)));
        Assert.Equal(("Mona Saud", $"/people/{Mona.Id}"), await FoundAsync(Omar, new MentionLink(MentionKind.Person, Mona.Id)));
        foreach ((MentionKind kind, long id) in new[] { (MentionKind.Task, task), (MentionKind.Project, Private), (MentionKind.Portfolio, portfolio), (MentionKind.Team, long.MaxValue), (MentionKind.Attachment, 1) })
            Assert.Null(await FoundAsync(Omar, new MentionLink(kind, id)));
    }

    private IMentionService MentionsOf(TestWorkspace.Member member) => Workspace.Server.Api<IMentionService>(member.Browser);

    private Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(TestWorkspace.Member writer, string text) => SuggestAsync(writer, new MentionSuggestForm { Text = text });

    private Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(TestWorkspace.Member writer, MentionSuggestForm form) => MentionsOf(writer).SuggestAsync(form, Ct);

    private async Task<IReadOnlyList<(string Name, bool IsLetIn)>> LetInAsync(long task) => (await SuggestAsync(Mona, new MentionSuggestForm { Text = "haddad", TaskId = task })).Select(item => (item.Name, item.IsLetIn)).ToList();

    private async Task<(string, string?)?> FoundAsync(TestWorkspace.Member reader, MentionLink link) =>
        await MentionsOf(reader).FindAsync(new MentionQuery { Kind = link.Kind, Id = link.Id }, Ct) is { Item: { } item } ? (item.Name, item.Path) : null;

    private Task<long> CommentAsync(TestWorkspace.Member author, NewCommentForm form) =>
        Workspace.Server.Api<ICommentService>(author.Browser).AddCommentAsync(form, Ct);
}

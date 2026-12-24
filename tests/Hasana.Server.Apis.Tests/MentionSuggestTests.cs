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
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class MentionSuggestTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly QueryCount _queries = new();

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _public;
    private long _private;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_queries)));
        });
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (await _workspace.CreateTeamAsync("Engineering"), TeamRole.Member));
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Saud", (_art, TeamRole.Lead));
        _public = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret plans", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task One_list_holds_every_kind_with_what_tells_each_apart_and_none_of_what_the_writer_may_not_read()
    {
        TestWorkspace.Member person = await _workspace.AddPersonToAsync("Orion Nasser", (_art, TeamRole.Member));
        long team = await _workspace.CreateTeamAsync("Orion crew");
        long project = await _mona.CreateProjectAsync("Orion film", _art);
        long portfolio = await PortfoliosOf(_mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Orion launches", TeamId = _art }, Ct);
        long task = await _mona.QuickAddAsync(_public, "Orion poster");
        long secret = await _mona.QuickAddAsync(_private, "Orion secret");
        await _mona.CreateProjectAsync("Orion hidden", (_art, ItemVisibility.Private));
        await PortfoliosOf(_mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Orion private", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(_omar, "orion");

        Assert.Equal(new MentionLink(MentionKind.Person, person.Id), found[0].Link);
        Assert.Equal(["Art"], found[0].Places);
        MentionLink[] expected = [new(MentionKind.Person, person.Id), new(MentionKind.Team, team), new(MentionKind.Project, project), new(MentionKind.Portfolio, portfolio), new(MentionKind.Task, task)];
        Assert.Equal(expected.ToHashSet(), found.Select(item => item.Link).ToHashSet());
        Assert.Equal(["Spring release"], found.Single(item => item.Link.Kind == MentionKind.Task).Places);
        Assert.Contains(new MentionLink(MentionKind.Task, secret), (await SuggestAsync(_mona, "orion secret")).Select(item => item.Link));
    }

    [Fact]
    public async Task A_deactivated_person_and_an_archived_project_are_never_listed()
    {
        TestWorkspace.Member gone = await _workspace.AddPersonAsync("Orion Nasser");
        long archived = await _mona.CreateProjectAsync("Orion film", _art);
        long task = await _mona.QuickAddAsync(_public, "Plan");
        await CommentAsync(_mona, new NewCommentForm { TaskId = task, Body = $"[](hasana:person/{gone.Id}) [](hasana:project/{archived})" });
        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        Assert.Empty(await SuggestAsync(_mona, "orion"));
        Assert.Empty(await SuggestAsync(_mona, string.Empty));
    }

    [Theory]
    [InlineData("{0}")]
    [InlineData("#{0}")]
    [InlineData(" #{0} ")]
    public async Task A_tasks_number_finds_it_first_though_it_is_closed(string typed)
    {
        long task = await _mona.QuickAddAsync(_public, "Fix the sign-in");
        await _mona.QuickAddAsync(_public, $"Follow up on {task}");
        await _workspace.SetStatusDirectlyAsync(task, WorkStatus.Done);

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(_omar, string.Format(typed, task));

        Assert.Equal(("Fix the sign-in", true), (found[0].Name, found[0].IsClosed));
        Assert.Equal(2, found.Count(item => item.Link.Kind == MentionKind.Task));
    }

    [Fact]
    public async Task A_number_of_a_task_the_writer_may_not_read_finds_nothing_and_Arabic_digits_count()
    {
        long secret = await _mona.QuickAddAsync(_private, "Hidden");
        string arabic = string.Concat(secret.ToString().Select(digit => (char)('٠' + digit - '0')));

        Assert.Empty(await SuggestAsync(_omar, $"#{secret}"));
        Assert.Equal("Hidden", (await SuggestAsync(_mona, arabic))[0].Name);
    }

    [Fact]
    public async Task The_best_match_leads_then_people_then_this_projects_tasks_and_closed_tasks_come_last()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", _art);
        await _mona.QuickAddAsync(other, "Nova banner");
        await _mona.QuickAddAsync(_public, "Nova cards");
        long closed = await _mona.QuickAddAsync(_public, "Nova");
        await _workspace.SetStatusDirectlyAsync(closed, WorkStatus.Done);
        await _mona.QuickAddAsync(_public, "The nova board");
        await _workspace.CreateTeamAsync("Nova");
        await _workspace.AddPersonAsync("Nova Zaki");

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(_mona, new MentionSuggestForm { Text = "nova", ProjectId = _public });

        Assert.Equal(["Nova", "Nova Zaki", "Nova cards", "Nova banner", "The nova board", "Nova"], found.Select(item => item.Name));
        Assert.Equal((MentionKind.Team, MentionKind.Task, true), (found[0].Link.Kind, found[^1].Link.Kind, found[^1].IsClosed));
    }

    [Theory]
    [InlineData("المشاريع الكبرى", "مشاريع")]
    [InlineData("مشاريع كبرى", "المشاريع")]
    [InlineData("خطة ٢٠٢٧", "2027")]
    public async Task Arabic_spellings_match_every_kind_as_in_search(string name, string typed)
    {
        await _workspace.AddPersonAsync(name);
        await _workspace.CreateTeamAsync(name);
        await _mona.CreateProjectAsync(name, _art);
        await PortfoliosOf(_mona).CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = _art }, Ct);
        await _mona.QuickAddAsync(_public, name);

        IReadOnlyList<MentionSuggestion> found = await SuggestAsync(_omar, typed);

        Assert.Equal([MentionKind.Person, MentionKind.Task, MentionKind.Team, MentionKind.Project, MentionKind.Portfolio], found.Select(item => item.Link.Kind).Order());
    }

    [Fact]
    public async Task Before_typing_come_the_people_on_the_task_then_those_the_writer_mentioned_last_each_once_and_not_the_writer()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        TestWorkspace.Member lina = await _workspace.AddPersonAsync("Lina Karim");
        long earlier = await _mona.QuickAddAsync(_public, "Earlier");
        long task = await _mona.QuickAddAsync(_public, "Now");
        await _mona.AssignAsync(task, sara.Id);
        await _omar.Followers.FollowTaskAsync(task, Ct);
        await CommentAsync(_mona, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:person/{lina.Id})" });
        await CommentAsync(_mona, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:team/{_art}) [](hasana:person/{sara.Id})" });
        await CommentAsync(_omar, new NewCommentForm { TaskId = earlier, Body = $"[](hasana:project/{_public})" });

        Assert.Equal(["Sara Nasser", "Omar Haddad", "Art", "Lina Karim"], (await SuggestAsync(_mona, new MentionSuggestForm { TaskId = task })).Select(item => item.Name));
        Assert.Equal(["Lina Karim", "Sara Nasser", "Art"], (await SuggestAsync(_mona, " ")).Select(item => item.Name).OrderByDescending(name => name == "Lina Karim").ThenByDescending(name => name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Only_a_person_who_cannot_read_the_task_is_marked_as_let_in_and_the_posted_Mention_lets_them_in()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Haddad", (_art, TeamRole.Member));
        long secret = await _mona.QuickAddAsync(_private, "Hidden");
        long open = await _mona.QuickAddAsync(_public, "Open");

        Assert.Equal([("Omar Haddad", true), ("Sara Haddad", false)], await LetInAsync(secret));
        Assert.All(await LetInAsync(open), item => Assert.False(item.IsLetIn));
        Assert.All(await SuggestAsync(_mona, "haddad"), item => Assert.False(item.IsLetIn));

        await CommentAsync(_mona, new NewCommentForm { TaskId = secret, Body = $"[](hasana:person/{_omar.Id}) [](hasana:person/{sara.Id})" });

        Assert.Equal(secret, (await _omar.Tasks.GetTaskAsync(secret, Ct)).Id);
        Assert.All(await LetInAsync(secret), item => Assert.False(item.IsLetIn));
    }

    [Fact]
    public async Task Suggesting_many_people_on_a_private_task_reads_as_often_as_suggesting_one()
    {
        long secret = await _mona.QuickAddAsync(_private, "Hidden");
        await LetInAsync(secret);

        int one = await _queries.OfAsync(() => LetInAsync(secret));
        for (int number = 0; number < 5; number++)
            await _workspace.AddPersonToAsync($"Sara Haddad {number}", (_art, number % 2 == 0 ? TeamRole.Member : TeamRole.Guest));

        int many = await _queries.OfAsync(() => LetInAsync(secret));

        Assert.Equal(one, many);
        Assert.Equal(["Omar Haddad", "Sara Haddad 1", "Sara Haddad 3"], (await LetInAsync(secret)).Where(item => item.IsLetIn).Select(item => item.Name));
    }

    [Fact]
    public async Task A_task_the_writer_may_not_read_adds_nobody_and_says_nothing_of_who_reads_it()
    {
        long secret = await _mona.QuickAddAsync(_private, "Hidden");

        Assert.Empty(await SuggestAsync(_omar, new MentionSuggestForm { TaskId = secret }));
        Assert.All(await SuggestAsync(_omar, new MentionSuggestForm { Text = "mona", TaskId = secret }), item => Assert.False(item.IsLetIn));
    }

    [Fact]
    public async Task A_task_read_only_by_following_it_does_not_name_its_private_project()
    {
        long secret = await _mona.QuickAddAsync(_private, "Hidden");
        await CommentAsync(_mona, new NewCommentForm { TaskId = secret, Body = $"[](hasana:person/{_omar.Id})" });

        Assert.Empty(Assert.Single(await SuggestAsync(_omar, "hidden")).Places);
    }

    [Fact]
    public async Task Words_longer_than_a_search_are_refused_and_signs_alone_find_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.SearchTooLong, () => SuggestAsync(_mona, new string('a', SearchForm.MAX_TEXT_LENGTH + 1)));
        Assert.Empty(await SuggestAsync(_mona, "%"));
    }

    [Fact]
    public async Task An_item_is_found_by_its_address_with_the_page_that_shows_it_only_for_who_may_read_it()
    {
        long task = await _mona.QuickAddAsync(_private, "Hidden");
        long portfolio = await PortfoliosOf(_mona).CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);

        Assert.Equal(("Hidden", $"/projects/{_private}?task={task}"), await FoundAsync(_mona, new MentionLink(MentionKind.Task, task)));
        Assert.Equal(("Secret plans", $"/projects/{_private}"), await FoundAsync(_mona, new MentionLink(MentionKind.Project, _private)));
        Assert.Equal(("Board", $"/portfolios/{portfolio}"), await FoundAsync(_mona, new MentionLink(MentionKind.Portfolio, portfolio)));
        Assert.Equal(("Art", $"/teams/{_art}"), await FoundAsync(_omar, new MentionLink(MentionKind.Team, _art)));
        Assert.Equal(("Mona Saud", $"/people/{_mona.Id}"), await FoundAsync(_omar, new MentionLink(MentionKind.Person, _mona.Id)));
        foreach ((MentionKind kind, long id) in new[] { (MentionKind.Task, task), (MentionKind.Project, _private), (MentionKind.Portfolio, portfolio), (MentionKind.Team, long.MaxValue), (MentionKind.Attachment, 1) })
            Assert.Null(await FoundAsync(_omar, new MentionLink(kind, id)));
    }

    private IPortfolioService PortfoliosOf(TestWorkspace.Member member) => _workspace.Server.Api<IPortfolioService>(member.Browser);

    private IMentionService MentionsOf(TestWorkspace.Member member) => _workspace.Server.Api<IMentionService>(member.Browser);

    private Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(TestWorkspace.Member writer, string text) => SuggestAsync(writer, new MentionSuggestForm { Text = text });

    private Task<IReadOnlyList<MentionSuggestion>> SuggestAsync(TestWorkspace.Member writer, MentionSuggestForm form) => MentionsOf(writer).SuggestAsync(form, Ct);

    private async Task<IReadOnlyList<(string Name, bool IsLetIn)>> LetInAsync(long task) => (await SuggestAsync(_mona, new MentionSuggestForm { Text = "haddad", TaskId = task })).Select(item => (item.Name, item.IsLetIn)).ToList();

    private async Task<(string, string?)?> FoundAsync(TestWorkspace.Member reader, MentionLink link) =>
        await MentionsOf(reader).FindAsync(new MentionQuery { Kind = link.Kind, Id = link.Id }, Ct) is { Item: { } item } ? (item.Name, item.Path) : null;

    private Task<long> CommentAsync(TestWorkspace.Member author, NewCommentForm form) =>
        _workspace.Server.Api<ICommentService>(author.Browser).AddCommentAsync(form, Ct);
}

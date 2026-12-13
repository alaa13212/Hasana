using System.Net;
using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>A set-up workspace on its own database, its workspace admin signed in, with people added and signed in on demand.</summary>
internal sealed class TestWorkspace : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _database;
    private readonly List<HasanaServer> _others = new();

    public HasanaServer Server { get; }

    public Member Admin { get; private set; } = null!;

    private TestWorkspace(string database, HasanaServer server)
    {
        _database = database;
        Server = server;
    }

    public static async Task<TestWorkspace> StartAsync(PostgresContainer postgres, Action<IWebHostBuilder>? configure = null)
    {
        string database = await postgres.TakeDatabaseAsync();
        TestWorkspace workspace = new(database, new HasanaServer(database, configure));
        CookieContainer browser = new();
        await workspace.Server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        SignInState state = await workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct);
        workspace.Admin = workspace.SignedIn(browser, state.Person!.Id);
        return workspace;
    }

    /// <summary>Fails unless <paramref name="call" /> is refused with <paramref name="expected" />.</summary>
    public static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    public async ValueTask DisposeAsync()
    {
        foreach (HasanaServer other in _others)
            await other.DisposeAsync();

        await Server.DisposeAsync();
    }

    /// <summary>Another web container on this workspace's database, as a second container of the same install.</summary>
    public HasanaServer AddServer(Action<IWebHostBuilder>? configure = null)
    {
        HasanaServer other = new(_database, configure);
        _others.Add(other);
        return other;
    }

    public async Task<long> CreateTeamAsync(string name, long? parentId = null) =>
        await Admin.Teams.CreateTeamAsync(new NewTeamForm { Name = name, ParentId = parentId }, Ct);

    /// <summary>Direct access to this workspace's database.</summary>
    public HasanaDbContext OpenDatabase() => TestDatabase.Open(_database);

    /// <summary>Makes a team lead-only.</summary>
    public async Task MakeLeadOnlyAsync(long teamId)
    {
        await using HasanaDbContext db = TestDatabase.Open(_database);
        await db.Teams.Where(team => team.Id == teamId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.IsLeadOnly, true), Ct);
    }

    /// <summary>Lets a team's members claim from its Intake.</summary>
    public async Task AllowClaimingAsync(long teamId)
    {
        await using HasanaDbContext db = TestDatabase.Open(_database);
        await db.Teams.Where(team => team.Id == teamId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.IsClaimingAllowed, true), Ct);
    }

    /// <summary>A person with a password account, added straight to the database, signed in in a browser of their own.</summary>
    public async Task<Member> AddPersonAsync(string name)
    {
        string email = $"{name.Replace(' ', '.').ToLowerInvariant()}@alnoor.example";
        Person person = new() { Name = name, Email = email, CreatedAt = HasanaServer.START };
        person.PasswordHash = new PasswordHasher<Person>().HashPassword(person, SetupTests.PASSWORD);
        await using (HasanaDbContext db = TestDatabase.Open(_database))
        {
            db.People.Add(person);
            await db.SaveChangesAsync(Ct);
        }

        CookieContainer browser = new();
        await Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = email, Password = SetupTests.PASSWORD }, Ct);
        return SignedIn(browser, person.Id);
    }

    /// <summary>A new person with the team and role of <paramref name="seat" />.</summary>
    public async Task<Member> AddPersonToAsync(string name, (long TeamId, TeamRole Role) seat)
    {
        Member person = await AddPersonAsync(name);
        await Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = seat.TeamId, PersonId = person.Id, Role = seat.Role }, Ct);
        return person;
    }

    private Member SignedIn(CookieContainer browser, long id) =>
        new(id, browser, Server.Api<ITeamService>(browser), Server.Api<IProjectService>(browser), Server.Api<ITaskService>(browser), Server.Api<ITaskHomeService>(browser), Server.Api<ICustomFieldService>(browser), Server.Api<ITagService>(browser), Server.Api<IFollowerService>(browser), Server.Api<IReviewService>(browser), Server.Api<ISubtaskSectionService>(browser), Server.Api<IDecisionRequestService>(browser));

    /// <summary>A signed-in person and the services as their browser calls them.</summary>
    internal sealed record Member(long Id, CookieContainer Browser, ITeamService Teams, IProjectService Projects, ITaskService Tasks, ITaskHomeService Homes, ICustomFieldService Fields, ITagService Tags, IFollowerService Followers, IReviewService Reviews, ISubtaskSectionService SubtaskSections, IDecisionRequestService DecisionRequests)
    {
        public Task<long> CreateProjectAsync(string name, long teamId) => CreateProjectAsync(name, (teamId, ProjectVisibility.Public));

        public Task<long> CreateProjectAsync(string name, (long TeamId, ProjectVisibility Visibility) place) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = place.TeamId, Visibility = place.Visibility }, Ct);

        public Task<long> CreateBacklogAsync(string name, long teamId) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = teamId, Kind = ProjectKind.Backlog }, Ct);

        public Task<long> QuickAddAsync(long projectId, string name) =>
            Tasks.QuickAddAsync(new QuickAddForm { ProjectId = projectId, Name = name }, Ct);

        public Task AssignAsync(long taskId, long personId) =>
            Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId }, Ct);

        public Task<long> QuickAddAsync(QuickAddForm form) => Tasks.QuickAddAsync(form, Ct);

        public Task AssignTeamAsync(long taskId, long teamId) =>
            Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, TeamId = teamId }, Ct);

        public Task HandOffAsync(long taskId, long teamId) =>
            Tasks.HandOffAsync(new SendToTeamForm { TaskId = taskId, TeamId = teamId }, Ct);

        public Task RenameAsync(long taskId, string name) =>
            Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = taskId, Name = name }, Ct);

        /// <summary>Saves a description over the one the task has now.</summary>
        public async Task DescribeAsync(long taskId, string description) =>
            await Tasks.DescribeTaskAsync(new TaskDescriptionForm
            {
                TaskId = taskId,
                Description = description,
                PreviousDescription = (await Tasks.GetTaskAsync(taskId, Ct)).Description,
            }, Ct);

        public Task ReturnAsync(long taskId, string note) =>
            Tasks.ReturnTaskAsync(new ReturnTaskForm { TaskId = taskId, Note = note }, Ct);
    }
}

using System.Net;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.PasswordResets;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>A set-up workspace on a shared or isolated database, its workspace admin signed in, with people added and signed in on demand.</summary>
internal sealed class TestWorkspace : IAsyncDisposable
{
    /// <summary>An entity id guaranteed not to exist in the test database.</summary>
    public const long UNKNOWN_ID = 999_999_999;

    private static readonly string PASSWORD_HASH = CreateFastPasswordHash();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly PostgresContainer _postgres;
    private readonly List<HasanaServer> _others = new();
    private readonly IsolatedDatabase? _isolatedDatabase;

    public HasanaSession Server { get; }

    public Member Admin { get; private set; } = null!;

    private TestWorkspace(PostgresContainer postgres, HasanaSession server, IsolatedDatabase? isolatedDatabase = null)
    {
        _postgres = postgres;
        Server = server;
        _isolatedDatabase = isolatedDatabase;
    }

    /// <summary>Starts a workspace on the shared set-up server and database.</summary>
    public static Task<TestWorkspace> StartAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = new(postgres, postgres.SharedSession());
        workspace.Admin = workspace.SignedIn(postgres.NewAdminBrowser(), (postgres.AdminId, SetupTests.ADMIN_EMAIL.ToLowerInvariant()));
        return Task.FromResult(workspace);
    }

    /// <summary>Starts a workspace on the shared set-up server with the extra MCP test tools registered.</summary>
    public static Task<TestWorkspace> StartWithAgentToolsAsync(PostgresContainer postgres)
    {
        TestWorkspace workspace = new(postgres, postgres.AgentToolsSession());
        workspace.Admin = workspace.SignedIn(postgres.NewAdminBrowser(), (postgres.AdminId, SetupTests.ADMIN_EMAIL.ToLowerInvariant()));
        return Task.FromResult(workspace);
    }

    /// <summary>Starts a custom-configured server against the shared set-up database.</summary>
    public static Task<TestWorkspace> StartAsync(PostgresContainer postgres, Action<IWebHostBuilder> configure)
    {
        HasanaServer server = new(postgres.SharedDatabase, configure);
        HasanaSession session = new(server, server.Clock, () => server.DisposeAsync());
        TestWorkspace workspace = new(postgres, session);
        workspace.Admin = workspace.SignedIn(postgres.NewAdminBrowser(), (postgres.AdminId, SetupTests.ADMIN_EMAIL.ToLowerInvariant()));
        return Task.FromResult(workspace);
    }

    /// <summary>Starts a workspace on its own isolated database and a pooled server that runs <paramref name="kind" />.</summary>
    public static async Task<TestWorkspace> StartIsolatedAsync(PostgresContainer postgres, IsolatedServer kind = IsolatedServer.Web) =>
        await SetUpAsync(new TestWorkspace(postgres, await postgres.TakeIsolatedSessionAsync(kind)));

    /// <summary>Starts a workspace on its own isolated database and a server built for it with <paramref name="configure" />.</summary>
    public static async Task<TestWorkspace> StartIsolatedAsync(PostgresContainer postgres, Action<IWebHostBuilder> configure)
    {
        IsolatedDatabase isolatedDatabase = await postgres.TakeIsolatedDatabaseAsync();
        HasanaServer server = new(isolatedDatabase.ConnectionString, configure);
        HasanaSession session = new(server, server.Clock, () => server.DisposeAsync());
        return await SetUpAsync(new TestWorkspace(postgres, session, isolatedDatabase));
    }

    /// <summary>Fails unless <paramref name="call" /> is refused with <paramref name="expected" />.</summary>
    public static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAnyAsync<RefusedException>(call)).Reason);

    /// <summary>What <paramref name="call" /> was refused for; null when it was accepted.</summary>
    public static async Task<Refusal?> OutcomeAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (RefusedException refused)
        {
            return refused.Reason;
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (HasanaServer other in _others)
            await other.DisposeAsync();

        await Server.DisposeAsync();
        if (_isolatedDatabase is not null)
            await _isolatedDatabase.DisposeAsync();
    }

    /// <summary>Another web container on this workspace's database, as a second container of the same install.</summary>
    public HasanaServer AddServer(Action<IWebHostBuilder>? configure = null)
    {
        HasanaServer other = new(Server.Database, configure ?? HasanaServer.WebOnly);
        _others.Add(other);
        return other;
    }

    public async Task<long> CreateTeamAsync(string name, long? parentId = null)
    {
        Team team = new() { Name = name.Trim(), ParentId = parentId, CreatedAt = Server.Clock.GetUtcNow() };
        await using HasanaDbContext db = Server.OpenDatabase();
        db.Teams.Add(team);
        db.DeliverableKinds.AddRange(DeliverableKind.BuiltInFor(team));
        await db.SaveChangesAsync(Ct);
        return team.Id;
    }

    /// <summary>The id of the team's built-in kind that carries <paramref name="carries" /> (a link or a pull request); a team may hold other kinds that carry a link too.</summary>
    public async Task<long> KindIdAsync(long teamId, DeliverableCarries carries)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        return await db.DeliverableKinds.Where(kind => kind.TeamId == teamId && kind.Carries == carries && kind.IsBuiltIn).Select(kind => kind.Id).FirstAsync(Ct);
    }

    /// <summary>Turns on the team's GitHub pull request kind straight in the database, whether or not a GitHub App is connected.</summary>
    public async Task TurnOnPullRequestKindAsync(long teamId)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.DeliverableKinds.Where(kind => kind.TeamId == teamId && kind.Carries == DeliverableCarries.PullRequest)
            .ExecuteUpdateAsync(setters => setters.SetProperty(kind => kind.IsOffered, true), Ct);
    }

    /// <summary>Direct access to this workspace's database.</summary>
    public HasanaDbContext OpenDatabase() => Server.OpenDatabase();

    /// <summary>Starts a Due date pause of the task now, as if someone were waited on.</summary>
    public async Task PauseAsync(long taskId)
    {
        await using HasanaDbContext db = OpenDatabase();
        db.DueDatePauses.Add(new DueDatePause { TaskId = taskId, PausedAt = Server.Clock.GetUtcNow() });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Waits until that many calls wait for a lock in this workspace's database, which must be its own.</summary>
    public Task WaitForBlockedAsync(int count) => Server.WaitForBlockedAsync(count);

    /// <summary>Starts <paramref name="changes" /> at once while another transaction holds for a second the rows <paramref name="holding" /> locks, so they queue for them in either order.</summary>
    public async Task WhileHeldAsync(FormattableString holding, params Func<Task>[] changes)
    {
        await using HasanaDbContext db = OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync(holding, Ct);
        Task running = Task.WhenAll(changes.Select(change => Task.Run(change, Ct)));
        await Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, Ct);
        await held.CommitAsync(Ct);
        await running;
    }

    /// <summary>How many items of <paramref name="kind" /> <paramref name="member" /> has across every Inbox queue.</summary>
    public async Task<int> ToldAsync(Member member, NoticeKind kind)
    {
        int count = 0;
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            count += (await Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Count(item => item.Kind == kind);

        return count;
    }

    /// <summary>Moves the clock past the Undo tokens' lifetime and waits for the queued ends of every undoable change to run.</summary>
    public async Task ExpireDateChangesAsync()
    {
        Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await using HasanaDbContext db = OpenDatabase();
        for (int tries = 0; await db.DateChanges.AnyAsync(Ct) || await db.AssignmentChanges.AnyAsync(Ct) || await db.StatusChanges.AnyAsync(Ct); tries++)
        {
            Assert.True(tries < 400, "The expiry job did not run: " + string.Join("; ", await db.Jobs.Select(job => job.Type + " " + job.Attempts + " " + job.LastError).ToListAsync(Ct)));
            Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }

    /// <summary>Lets the job worker run until only <paramref name="count" /> files are kept.</summary>
    public async Task RunJobsUntilFilesKeptAsync(int count)
    {
        for (int attempt = 0; attempt < 400 && Server.Files.Keys.Count > count; attempt++)
        {
            Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Equal(count, Server.Files.Keys.Count);
    }

    /// <summary>Gives a task a status straight in the database, as a review, a decision or a closing action would.</summary>
    public async Task SetStatusDirectlyAsync(long taskId, WorkStatus status)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        TaskItem task = await db.Tasks.SingleAsync(candidate => candidate.Id == taskId, Ct);
        task.SetStatus(status, Server.Clock.GetUtcNow());
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Has the author ask the reviewer to review the task and the reviewer approve, which brings the task to Approved.</summary>
    public async Task ApproveAsync(long taskId, (Member Author, Member Reviewer) people)
    {
        await people.Author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = [people.Reviewer.Id] }] }, Ct);
        long deliverableId = (await people.Reviewer.Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables[0].Id;
        await people.Reviewer.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = taskId, DeliverableId = deliverableId, Round = 1, Verdict = Verdict.Approve }, Ct);
    }

    /// <summary>Makes a team lead-only.</summary>
    public async Task MakeLeadOnlyAsync(long teamId)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.Teams.Where(team => team.Id == teamId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.IsLeadOnly, true), Ct);
    }

    /// <summary>Lets a team's members claim from its Intake.</summary>
    public async Task AllowClaimingAsync(long teamId)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.Teams.Where(team => team.Id == teamId).ExecuteUpdateAsync(setters => setters.SetProperty(team => team.IsClaimingAllowed, true), Ct);
    }

    /// <summary>A person with a password account, added straight to the database, signed in in a browser of their own.</summary>
    public Task<Member> AddPersonAsync(string name) => AddAccountAsync(new AccountSpec(name, IsAdmin: false));

    /// <summary>A workspace admin with a password account, added straight to the database, signed in in a browser of their own.</summary>
    public Task<Member> AddAdminAsync(string name) => AddAccountAsync(new AccountSpec(name, IsAdmin: true));

    /// <summary>A reset of the password of <paramref name="member" /> in a new browser, ready to be sent.</summary>
    public async Task<Func<Task>> PrepareResetAsync(Member member)
    {
        string token = await CreateResetLinkAsync(member);
        IPasswordResetService resets = Server.Api<IPasswordResetService>(new CookieContainer());
        return () => resets.ResetAsync(new PasswordResetForm { Token = token, Password = SetupTests.PASSWORD }, Ct);
    }

    /// <summary>The secret of a new password reset link for <paramref name="member" />.</summary>
    public async Task<string> CreateResetLinkAsync(Member member)
    {
        SecretToken token = SecretToken.Create();
        await using HasanaDbContext db = Server.OpenDatabase();
        db.PasswordResets.Add(new PasswordReset { PersonId = member.Id, TokenHash = token.Hash, ExpiresAt = Server.Clock.GetUtcNow() + PasswordResetLink.LIFETIME });
        await db.SaveChangesAsync(Ct);
        return token.Value;
    }

    /// <summary>Resets the password of <paramref name="member" /> to <see cref="SetupTests.PASSWORD" /> in <paramref name="browser" />.</summary>
    public async Task ResetPasswordAsync(Member member, CookieContainer browser) =>
        await Server.Api<IPasswordResetService>(browser).ResetAsync(new PasswordResetForm { Token = await CreateResetLinkAsync(member), Password = SetupTests.PASSWORD }, Ct);

    /// <summary>A new person with the team and role of <paramref name="seat" />.</summary>
    public Task<Member> AddPersonToAsync(string name, (long TeamId, TeamRole Role) seat) =>
        AddAccountAsync(new AccountSpec(name, IsAdmin: false, seat));

    private async Task<Member> AddAccountAsync(AccountSpec account)
    {
        string slug = account.Name.Replace(' ', '.').ToLowerInvariant();
        string email = $"{slug}.{_postgres.NextUniqueId()}@alnoor.example";
        Person person = new()
        {
            Name = account.Name,
            Email = email,
            PasswordHash = PASSWORD_HASH,
            IsWorkspaceAdmin = account.IsAdmin,
            CreatedAt = HasanaServer.START,
        };
        await using (HasanaDbContext db = Server.OpenDatabase())
        {
            db.People.Add(person);
            if (account.Seat is { } membership)
                db.TeamMemberships.Add(new TeamMembership { TeamId = membership.TeamId, Person = person, Role = membership.Role });

            await db.SaveChangesAsync(Ct);
        }

        CookieContainer browser = Server.CreateSessionBrowser(person.Id);
        return SignedIn(browser, (person.Id, email));
    }

    private Member SignedIn(CookieContainer browser, (long Id, string Email) account) =>
        new(account.Id, account.Email, browser, Server.Api<ITeamService>(browser), Server.Api<IProjectService>(browser), Server.Api<ITaskService>(browser), Server.Api<ITaskHomeService>(browser), Server.Api<ICustomFieldService>(browser), Server.Api<ITagService>(browser), Server.Api<IFollowerService>(browser), Server.Api<IReviewService>(browser), Server.Api<ISubtaskSectionService>(browser), Server.Api<IDecisionRequestService>(browser), Server.Api<ITaskDateService>(browser), Server.Api<ITaskUndoService>(browser));

    private static async Task<TestWorkspace> SetUpAsync(TestWorkspace workspace)
    {
        CookieContainer browser = new();
        await workspace.Server.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);
        SignInState state = await workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct);
        workspace.Admin = workspace.SignedIn(browser, (state.Person!.Id, SetupTests.ADMIN_EMAIL.ToLowerInvariant()));
        return workspace;
    }

    private static string CreateFastPasswordHash()
    {
        PasswordHasher<Person> hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 1 }));
        return hasher.HashPassword(new Person(), SetupTests.PASSWORD);
    }

    private readonly record struct AccountSpec(string Name, bool IsAdmin, (long TeamId, TeamRole Role)? Seat = null);

    /// <summary>A signed-in person and the services as their browser calls them.</summary>
    internal sealed record Member(long Id, string Email, CookieContainer Browser, ITeamService Teams, IProjectService Projects, ITaskService Tasks, ITaskHomeService Homes, ICustomFieldService Fields, ITagService Tags, IFollowerService Followers, IReviewService Reviews, ISubtaskSectionService SubtaskSections, IDecisionRequestService DecisionRequests, ITaskDateService Dates, ITaskUndoService Undo)
    {
        public Task<long> CreateProjectAsync(string name, long teamId) => CreateProjectAsync(name, (teamId, ItemVisibility.Public));

        public Task<long> CreateProjectAsync(string name, (long TeamId, ItemVisibility Visibility) place) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = place.TeamId, Visibility = place.Visibility }, Ct);

        public Task<long> CreateBacklogAsync(string name, long teamId) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = teamId, Kind = ProjectKind.Backlog }, Ct);

        public Task<long> QuickAddAsync(long projectId, string name) =>
            Tasks.QuickAddAsync(new QuickAddForm { ProjectId = projectId, Name = name }, Ct);

        public Task AssignAsync(long taskId, long personId) =>
            Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId }, Ct);

        public Task<long> QuickAddAsync(QuickAddForm form) => Tasks.QuickAddAsync(form, Ct);

        /// <summary>Adds a task named <paramref name="name" /> to the project and assigns it to themselves.</summary>
        public async Task<long> QuickAddOwnAsync(long projectId, string name)
        {
            long task = await QuickAddAsync(projectId, name);
            await AssignAsync(task, Id);
            return task;
        }

        /// <summary>Requests approval of the task with one deliverable that <paramref name="reviewers" /> review.</summary>
        public Task RequestApprovalAsync(long taskId, params Member[] reviewers) =>
            Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] }, Ct);

        /// <summary>The id of the first deliverable of the task's review.</summary>
        public async Task<long> FirstDeliverableIdAsync(long taskId) => (await Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables[0].Id;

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

        /// <summary>Asks the decider of <paramref name="ask" /> its question as a Decision request on the task, has them pick its first option, and returns the request's id.</summary>
        public async Task<long> AskDecidedAsync(long taskId, (string Question, Member Decider) ask)
        {
            (string question, Member decider) = ask;
            await DecisionRequests.AskAsync(new DecisionRequestForm
            {
                TaskId = taskId,
                Question = question,
                DeciderId = decider.Id,
                Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }],
            }, Ct);
            DecisionRequestView request = (await decider.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!.Single(item => item.Rounds[^1].Question == question);
            await decider.DecisionRequests.DecideAsync(new DecideForm
            {
                TaskId = taskId,
                DecisionRequestId = request.Id,
                Version = request.Version,
                Outcome = DecisionOutcome.OptionPicked,
                OptionId = request.Rounds[^1].Options[0].Id,
            }, Ct);
            return request.Id;
        }
    }
}

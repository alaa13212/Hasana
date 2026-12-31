using Hasana.Application.Pins;
using System.Net;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.PasswordResets;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Localisation;
using Hasana.Domain.Inbox;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Shifting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Hasana.Domain.Visibility;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>A set-up workspace, its workspace admin signed in, with people added and signed in on demand.</summary>
internal sealed class TestWorkspace : IAsyncDisposable
{
    /// <summary>An entity id guaranteed not to exist in the test database.</summary>
    public const long UNKNOWN_ID = 999_999_999;

    private const int DAYS_TO_ACCEPTED_DUE = 30;

    private static readonly string PASSWORD_HASH = CreateFastPasswordHash();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly PostgresContainer _postgres;
    private readonly List<HasanaSession> _others = new();

    public HasanaSession Server { get; }

    public Member Admin { get; private set; } = null!;

    private TestWorkspace(PostgresContainer postgres, HasanaSession server)
    {
        _postgres = postgres;
        Server = server;
    }

    /// <summary>Starts a workspace with the workspace admin that tests share.</summary>
    public static async Task<TestWorkspace> StartAsync(PostgresContainer postgres) => SignedInAsAdmin(new TestWorkspace(postgres, postgres.SharedSession()));

    /// <summary>Starts a workspace on the server with the extra MCP test tools.</summary>
    public static Task<TestWorkspace> StartWithAgentToolsAsync(PostgresContainer postgres) => StartAloneAsync(postgres, ServerKind.AgentTools);

    /// <summary>Starts a workspace on a server built for it with <paramref name="configure" />.</summary>
    public static Task<TestWorkspace> StartAsync(PostgresContainer postgres, Action<IWebHostBuilder> configure) => StartAloneAsync(postgres, configure);

    /// <summary>Starts a workspace with a workspace admin of its own on the server that runs <paramref name="kind" />.</summary>
    public static async Task<TestWorkspace> StartAloneAsync(PostgresContainer postgres, ServerKind kind = ServerKind.Web) =>
        await WithOwnAdminAsync(new TestWorkspace(postgres, await postgres.TakeSessionAsync(kind)));

    /// <summary>Starts a workspace with a workspace admin of its own on <paramref name="server" />.</summary>
    public static Task<TestWorkspace> StartAloneAsync(PostgresContainer postgres, HasanaServer server) =>
        WithOwnAdminAsync(new TestWorkspace(postgres, new HasanaSession(server, HasanaServer.START, new OwnRows())));

    /// <summary>Starts a workspace with a workspace admin of its own on a server built for it with <paramref name="configure" />.</summary>
    public static async Task<TestWorkspace> StartAloneAsync(PostgresContainer postgres, Action<IWebHostBuilder> configure)
    {
        HasanaServer server = new(postgres.SharedDatabase, builder =>
        {
            configure(builder);
            HasanaServer.WorkersStartedByTests(builder);
        });
        HasanaSession session = new(server, HasanaServer.START, new OwnRows(), () => server.DisposeAsync());
        await session.StartWorkersAsync();
        return await WithOwnAdminAsync(new TestWorkspace(postgres, session));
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
        foreach (HasanaSession other in _others)
            await other.DisposeAsync();

        await Server.DisposeAsync();
    }

    /// <summary>Another web container on this workspace's database, as a second container of the same install.</summary>
    public HasanaSession AddServer(Action<IWebHostBuilder>? configure = null)
    {
        HasanaSession other = Server.On(new HasanaServer(Server.Database, builder =>
        {
            (configure ?? HasanaServer.WebOnly)(builder);
            HasanaServer.WorkersStartedByTests(builder);
        }));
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

    /// <summary>The id of the team's current built-in kind that carries <paramref name="carries" /> (a link or a pull request); a team may hold other kinds that carry a link too.</summary>
    public async Task<long> KindIdAsync(long teamId, DeliverableCarries carries)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        return await db.DeliverableKinds.Where(kind => kind.TeamId == teamId && kind.Carries == carries && kind.IsBuiltIn && !kind.IsReplaced).Select(kind => kind.Id).FirstAsync(Ct);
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

    /// <summary>Has more new tasks at <paramref name="place" /> wait on <paramref name="blockingId" />, one after another, than a shift follows.</summary>
    public async Task AddLongChainAsync(long blockingId, (Member Maker, long ProjectId) place)
    {
        await using HasanaDbContext db = OpenDatabase();
        for (int step = 0; step <= HeldDownstream.MAX_DEPTH; step++)
        {
            long next = await place.Maker.QuickAddAsync(place.ProjectId, $"Step {step}");
            db.Dependencies.Add(new Dependency { BlockingTaskId = blockingId, BlockedTaskId = next, Type = DependencyType.FinishToStart });
            blockingId = next;
        }

        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Waits until that many calls wait for a lock in this workspace's database, which must be its own.</summary>
    public Task WaitForBlockedAsync(int count) => Server.WaitForBlockedAsync(count);

    /// <summary>Starts <paramref name="changes" /> at once while another transaction holds the rows <paramref name="holding" /> locks until they queue for them, in either order.</summary>
    public async Task WhileHeldAsync(FormattableString holding, params Func<Task>[] changes)
    {
        await using HasanaDbContext db = OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync(holding, Ct);
        Task running = Task.WhenAll(changes.Select(change => Task.Run(change, Ct)));
        await Server.LetQueueAsync(changes.Length);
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

    /// <summary>Ends the offer to undo a change <paramref name="member" /> made, as <paramref name="offer" /> says.</summary>
    public Task EndOfferAsync(Member member, (Guid Token, HeldEnd End) offer) => offer.End switch
    {
        HeldEnd.Closed => member.Undo.CloseAsync(offer.Token, Ct),
        HeldEnd.Undone => member.Undo.UndoAsync(offer.Token, Ct),
        _ => ExpireDateChangesAsync(),
    };

    /// <summary>Moves the clock past the Undo tokens' lifetime and runs the queued ends of every undoable change.</summary>
    public async Task ExpireDateChangesAsync()
    {
        Server.Clock.Advance(TimeSpan.FromMinutes(5));
        using DueJobs jobs = new(Server, JobRunner<TaskUndoExpiry>.Type);
        await jobs.RunUntilAsync(async () =>
        {
            await using HasanaDbContext db = OpenDatabase();
            return !await db.DateChanges.AnyAsync(Ct) && !await db.AssignmentChanges.AnyAsync(Ct) && !await db.StatusChanges.AnyAsync(Ct) && !await db.MergeChanges.AnyAsync(Ct);
        }, "The expiry job did not run.");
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

    /// <summary>Makes <paramref name="member" /> a Follower of a task straight in the database.</summary>
    public async Task FollowDirectlyAsync(long taskId, Member member)
    {
        await using HasanaDbContext db = OpenDatabase();
        db.TaskFollowers.Add(new TaskFollower { TaskId = taskId, PersonId = member.Id });
        await db.SaveChangesAsync(Ct);
    }

    /// <summary>Removes a deliverable with its rounds straight in the database.</summary>
    public async Task RemoveDeliverableDirectlyAsync(long deliverableId)
    {
        await using HasanaDbContext db = OpenDatabase();
        await db.Deliverables.Where(deliverable => deliverable.Id == deliverableId).ExecuteDeleteAsync(Ct);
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

    /// <summary>Adds teams and people built by <paramref name="build" /> in one database save.</summary>
    public async Task<T> SeedAsync<T>(Func<Seeder, T> build)
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        T result = build(new Seeder(this, db, Server.Clock.GetUtcNow()));
        await db.SaveChangesAsync(Ct);
        return result;
    }

    /// <summary>A signed-in handle for a <paramref name="person" /> already saved to this workspace.</summary>
    public Member MemberFor(Person person)
    {
        DateTimeOffset issuedAt = Server.Clock.GetUtcNow();
        return SignedIn(() => Server.CreateSessionBrowser(person.Id, issuedAt), (person.Id, person.Email));
    }

    private async Task<Member> AddAccountAsync(AccountSpec account)
    {
        Person person = CreatePerson(account);

        await using (HasanaDbContext db = Server.OpenDatabase())
        {
            db.People.Add(person);
            if (account.Seat is { } membership)
                db.TeamMemberships.Add(new TeamMembership { TeamId = membership.TeamId, Person = person, Role = membership.Role });

            await db.SaveChangesAsync(Ct);
        }

        return MemberFor(person);
    }

    private Person CreatePerson(AccountSpec account)
    {
        string email = account.Email ?? $"{account.Name.Replace(' ', '.').ToLowerInvariant()}.{_postgres.NextUniqueId()}@alnoor.example";
        Person person = new()
        {
            Name = account.Name,
            Email = email,
            PasswordHash = PASSWORD_HASH,
            IsWorkspaceAdmin = account.IsAdmin,
            CreatedAt = HasanaServer.START,
        };
        if (account.Language is { } language)
            person.Language = language;

        return person;
    }

    private Member SignedIn(Func<CookieContainer> createBrowser, (long Id, string Email) account) =>
        new(account.Id, account.Email, Server, createBrowser);

    /// <summary><paramref name="workspace" /> with a workspace admin of its own, like the one all share.</summary>
    private static async Task<TestWorkspace> WithOwnAdminAsync(TestWorkspace workspace)
    {
        SetupForm form = SetupTests.Form();
        workspace.Admin = await workspace.AddAccountAsync(new AccountSpec(form.AdminName, IsAdmin: true) { Email = form.AdminEmail.ToLowerInvariant(), Language = form.AdminLanguage });
        return workspace;
    }

    private static TestWorkspace SignedInAsAdmin(TestWorkspace workspace)
    {
        workspace.Admin = workspace.SignedIn(workspace._postgres.NewAdminBrowser, (workspace._postgres.AdminId, SetupTests.ADMIN_EMAIL.ToLowerInvariant()));
        return workspace;
    }

    private static string CreateFastPasswordHash()
    {
        PasswordHasher<Person> hasher = new(Options.Create(new PasswordHasherOptions { IterationCount = 1 }));
        return hasher.HashPassword(new Person(), SetupTests.PASSWORD);
    }

    private readonly record struct AccountSpec(string Name, bool IsAdmin, (long TeamId, TeamRole Role)? Seat = null)
    {
        /// <summary>The account's email; one no other has when it is null.</summary>
        public string? Email { get; init; }

        public Language? Language { get; init; }
    }

    /// <summary>A signed-in person and the services as their browser calls them.</summary>
    internal sealed record Member(long Id, string Email, HasanaSession Server, Func<CookieContainer> CreateBrowser)
    {
        private CookieContainer? _browser;

        public CookieContainer Browser
        {
            get => _browser ??= CreateBrowser();
            init => _browser = value;
        }

        public ITeamService Teams => Server.Api<ITeamService>(Browser);

        public IProjectService Projects => Server.Api<IProjectService>(Browser);

        public ITaskService Tasks => Server.Api<ITaskService>(Browser);

        public ITaskHomeService Homes => Server.Api<ITaskHomeService>(Browser);

        public ICustomFieldService Fields => Server.Api<ICustomFieldService>(Browser);

        public ITagService Tags => Server.Api<ITagService>(Browser);

        public IFollowerService Followers => Server.Api<IFollowerService>(Browser);

        public IReviewService Reviews => Server.Api<IReviewService>(Browser);

        public ISubtaskSectionService SubtaskSections => Server.Api<ISubtaskSectionService>(Browser);

        public IDecisionRequestService DecisionRequests => Server.Api<IDecisionRequestService>(Browser);

        public ITaskDateService Dates => Server.Api<ITaskDateService>(Browser);

        public ITaskUndoService Undo => Server.Api<ITaskUndoService>(Browser);

        public IPinService Pins => Server.Api<IPinService>(Browser);

        public Task<long> CreateProjectAsync(string name, long teamId) => CreateProjectAsync(name, (teamId, ItemVisibility.Public));

        public Task<long> CreateProjectAsync(string name, (long TeamId, ItemVisibility Visibility) place) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = place.TeamId, Visibility = place.Visibility }, Ct);

        public Task<long> CreateBacklogAsync(string name, long teamId) =>
            Projects.CreateProjectAsync(new NewProjectForm { Name = name, TeamId = teamId, Kind = ProjectKind.Backlog }, Ct);

        public Task<long> QuickAddAsync(long projectId, string name) =>
            Tasks.QuickAddAsync(new QuickAddForm { ProjectId = projectId, Name = name }, Ct);

        public Task AssignAsync(long taskId, long personId) =>
            Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId }, Ct);

        /// <summary>Assigns a task waiting in an Intake to the person with <paramref name="personId" />, due <see cref="DAYS_TO_ACCEPTED_DUE" /> days from today.</summary>
        public Task AcceptAsync(long taskId, long personId) => AcceptAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId });

        /// <summary>Assigns a task waiting in an Intake as <paramref name="form" /> asks, due <see cref="DAYS_TO_ACCEPTED_DUE" /> days from today.</summary>
        public Task<AssignmentChangeResult> AcceptAsync(AssignTaskForm form)
        {
            form.DueDate = DateOnly.FromDateTime(Server.Clock.GetUtcNow().UtcDateTime).AddDays(DAYS_TO_ACCEPTED_DUE);
            return Tasks.AssignTaskAsync(form, Ct);
        }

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

        /// <summary>Saves a description and leaves it.</summary>
        public Task DescribeAsync(long taskId, string description) =>
            Tasks.DescribeTaskAsync(new TaskDescriptionForm
            {
                TaskId = taskId,
                Description = description,
                IsLeaving = true,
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

    /// <summary>Queues teams and people on one <see cref="HasanaDbContext" /> for a single save.</summary>
    internal sealed class Seeder(TestWorkspace workspace, HasanaDbContext db, DateTimeOffset now)
    {
        public Team Team(string name, Team? parent = null)
        {
            Team team = new() { Name = name.Trim(), Parent = parent, CreatedAt = now };
            db.Teams.Add(team);
            db.DeliverableKinds.AddRange(DeliverableKind.BuiltInFor(team));
            return team;
        }

        public Person Person(string name, (Team Team, TeamRole Role)? seat = null)
        {
            Person person = workspace.CreatePerson(new AccountSpec(name, IsAdmin: false));
            db.People.Add(person);
            if (seat is { } membership)
                db.TeamMemberships.Add(new TeamMembership { Team = membership.Team, Person = person, Role = membership.Role });

            return person;
        }
    }
}

using Hasana.Application.Activity;
using Hasana.Application.Filtering;
using Hasana.Application.Goals;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Huda cancels the invite of Omar, whom something of Lina's names by his id alone.</summary>
public sealed class InvitedPersonReferenceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<ActivityKind> PersonKinds => [.. ActivityKindExtensions.PERSON_KINDS];

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private SentInvite _sent = null!;
    private long _omar;
    private long _studio;
    private long _project;
    private long _task;

    private string Mention => $"Ask [@Omar](hasana:person/{_omar})";

    private IRuleService Rules => _workspace.Server.Api<IRuleService>(_lina.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_studio, TeamRole.Lead));
        _project = await _lina.CreateProjectAsync("Atlas", _studio);
        _task = await _lina.QuickAddAsync(_project, "Draw the map");
        _sent = await _workspace.Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(InviteTests.Form(), Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        _omar = await db.Invites.Where(invite => invite.Id == _sent.Id).Select(invite => invite.PersonId).SingleAsync(Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [MemberData(nameof(PersonKinds))]
    public async Task Someone_a_tasks_history_names_stays_and_the_history_can_be_read(ActivityKind kind)
    {
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TaskActivities.Add(new TaskActivity { TaskId = _task, ActorId = _lina.Id, Kind = kind, TargetId = _omar, At = _workspace.Server.Clock.GetUtcNow() });
            await db.SaveChangesAsync(Ct);
        }

        await CancelAsync();

        Assert.Contains(await _workspace.Server.Api<ITaskActivityService>(_lina.Browser).GetActivityAsync(_task, Ct), entry => entry.Kind == kind && entry.Target?.Id == _omar);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Someone_a_rule_names_stays(bool isInTemplate, bool isInCondition)
    {
        RuleForm rule = isInCondition ? RuleOn(_omar) : RuleFollowedBy(_omar);

        await SaveAsync(rule, isInTemplate);
        await CancelAsync();

        Assert.True(await IsKeptAsync());
    }

    [Fact]
    public async Task A_template_rule_that_compares_something_else_with_their_id_does_not_keep_the_person()
    {
        RuleForm rule = RuleOn(_omar);
        rule.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [$"{_omar}"] }] };

        await SaveAsync(rule, isInTemplate: true);
        await CancelAsync();

        Assert.False(await IsKeptAsync());
    }

    [Theory]
    [InlineData(Described.Task)]
    [InlineData(Described.Project)]
    [InlineData(Described.Goal)]
    [InlineData(Described.Template)]
    public async Task Someone_only_the_history_of_a_description_mentions_stays(Described item)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        if (item == Described.Task)
        {
            await _lina.DescribeAsync(_task, Mention);
            await db.Tasks.ExecuteUpdateAsync(setters => setters.SetProperty(task => task.Description, string.Empty), Ct);
        }
        else if (item == Described.Project)
        {
            await _workspace.Server.Api<IProjectOverviewService>(_lina.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = Mention }, Ct);
            await db.Projects.ExecuteUpdateAsync(setters => setters.SetProperty(project => project.Description, string.Empty), Ct);
        }
        else if (item == Described.Template)
        {
            await _workspace.Server.Api<IProjectTemplateService>(_lina.Browser).DescribeTemplateAsync(new ProjectTemplateDescriptionForm { TemplateId = await CreateTemplateAsync(), Description = Mention }, Ct);
            await db.ProjectTemplates.ExecuteUpdateAsync(setters => setters.SetProperty(template => template.Description, string.Empty), Ct);
        }
        else
        {
            IGoalService goals = _workspace.Server.Api<IGoalService>(_lina.Browser);
            GoalPeriod year = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
            await goals.DescribeAsync(new GoalDescriptionForm { GoalId = await goals.CreateGoalAsync(new NewGoalForm { Name = "Growth", TeamId = _studio, Period = year }, Ct), Description = Mention }, Ct);
            await db.Goals.ExecuteUpdateAsync(setters => setters.SetProperty(goal => goal.Description, string.Empty), Ct);
        }

        await CancelAsync();

        Assert.True(await IsKeptAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Of_a_mention_and_a_cancelling_at_the_same_moment_the_first_wins(bool isMentionFirst)
    {
        Func<Task> mention = () => _lina.DescribeAsync(_task, Mention);

        (Refusal?, Refusal?) outcomes = await _workspace.Server.InTurnAsync(OmarHeld(), isMentionFirst ? (mention, CancelAsync) : (CancelAsync, mention));

        Assert.Equal((null, null), outcomes);
        Assert.Equal(isMentionFirst, await IsKeptAsync());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task Of_a_rule_and_a_cancelling_at_the_same_moment_the_first_wins(bool isInTemplate, bool isRuleFirst)
    {
        long? template = isInTemplate ? await CreateTemplateAsync() : null;
        Func<Task> save = () => SaveAsync(RuleFollowedBy(_omar), template);

        (Refusal?, Refusal?) outcomes = await _workspace.Server.InTurnAsync(OmarHeld(), isRuleFirst ? (save, CancelAsync) : (CancelAsync, save));

        Assert.Equal((null, isRuleFirst ? null : Refusal.UnknownPerson), outcomes);
        Assert.Equal(isRuleFirst, await IsKeptAsync());
    }

    private FormattableString OmarHeld() => $"SELECT 1 FROM people WHERE id = {_omar} FOR UPDATE";

    private Task CancelAsync() => _workspace.Server.Api<IInviteService>(_workspace.Admin.Browser).CancelAsync(_sent.Id, Ct);

    private async Task<bool> IsKeptAsync() => (await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).ListAsync(Ct)).Any(person => person.Id == _omar);

    private RuleForm RuleFollowedBy(long personId) => new()
    {
        Holder = RuleHolder.OfProject(_project),
        Name = "Follow",
        Trigger = RuleCast.Added,
        Actions = [new RuleActionForm { Kind = RuleActionKind.AddFollowers, FollowerIds = [personId] }],
    };

    private RuleForm RuleOn(long personId) => new()
    {
        Holder = RuleHolder.OfProject(_project),
        Name = "Say",
        Trigger = RuleCast.Added,
        Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [$"{personId}"] }] },
        Actions = [RuleCast.Say("Hello")],
    };

    private async Task SaveAsync(RuleForm rule, bool isInTemplate) => await SaveAsync(rule, isInTemplate ? await CreateTemplateAsync() : null);

    /// <summary>Has Lina save <paramref name="rule" /> in the project template with <paramref name="templateId" />, or in the project when null.</summary>
    private Task SaveAsync(RuleForm rule, long? templateId) => templateId is { } id
        ? _workspace.Server.Api<IProjectTemplatePartService>(_lina.Browser).SaveRuleAsync(new TemplateRuleForm { TemplateId = id, Rule = rule }, Ct)
        : Rules.SaveRuleAsync(rule, Ct);

    private Task<long> CreateTemplateAsync() =>
        _workspace.Server.Api<IProjectTemplateService>(_lina.Browser).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Campaign", TeamId = _studio }, Ct);

    /// <summary>What has a description.</summary>
    public enum Described
    {
        Task,
        Project,
        Goal,
        Template,
    }
}

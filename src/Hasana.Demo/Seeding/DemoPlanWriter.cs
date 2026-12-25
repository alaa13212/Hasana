using System.Globalization;
using System.Text.Json;
using Hasana.Application.Decisions;
using Hasana.Application.Goals;
using Hasana.Application.Portfolios;
using Hasana.Application.TaskTemplates;
using Hasana.Demo.Data;
using Hasana.Demo.Extensions;
using Hasana.Domain.Goals;

namespace Hasana.Demo.Seeding;

/// <summary>Writes what is made of projects and tasks: Recorded decisions, Task templates, portfolios and Goals.</summary>
internal sealed class DemoPlanWriter(DemoScript script)
{
    public void Write()
    {
        foreach (DemoProject project in script.Data.Projects)
            WriteRecords(project);

        foreach (DemoPortfolio portfolio in script.Data.Portfolios)
            WritePortfolio(portfolio);

        foreach (DemoGoal goal in script.Data.Goals)
            WriteGoal(goal);
    }

    private void WriteRecords(DemoProject project)
    {
        foreach (DemoRecordedDecision decision in project.Decisions)
        {
            DemoThread thread = ThreadAfter([project.Key, .. decision.Tasks]);
            thread.On(decision.Day, new DemoDeed(decision.By, $"record \"{decision.What}\"", services => services.GetRequiredService<IRecordedDecisionService>().RecordAsync(new RecordDecisionForm
            {
                ProjectId = script.IdOf(DemoKind.PROJECT, project.Key),
                What = decision.What,
                Why = decision.Why,
                DeciderIds = script.IdsOf(DemoKind.PERSON, decision.Deciders).ToList(),
                TaskIds = script.IdsOf(DemoKind.TASK, decision.Tasks).ToList(),
                DecidedOn = script.Days.DateOf(decision.Day),
            }, default)));
        }

        foreach (string template in project.Templates)
        {
            ThreadAfter([project.Key, template]).On(project.Day + 1, new DemoDeed(project.Owner, $"save \"{template}\" as a template", services => services.GetRequiredService<ITaskTemplateService>()
                .SaveTaskAsTemplateAsync(new TaskAsTemplateForm { TaskId = script.IdOf(DemoKind.TASK, template), ProjectId = script.IdOf(DemoKind.PROJECT, project.Key), Name = template }, default)));
        }
    }

    private void WritePortfolio(DemoPortfolio portfolio)
    {
        DemoThread thread = ThreadAfter([.. portfolio.Projects, .. portfolio.Portfolios]);
        thread.On(portfolio.Day, new DemoDeed(portfolio.By, $"make the portfolio {portfolio.Name}", async services =>
        {
            IPortfolioService portfolios = services.GetRequiredService<IPortfolioService>();
            long id = await portfolios.CreatePortfolioAsync(new NewPortfolioForm
            {
                Name = portfolio.Name,
                TeamId = script.IdOf(DemoKind.TEAM, portfolio.Team),
                Visibility = portfolio.Visibility,
                MemberIds = script.IdsOf(DemoKind.PERSON, portfolio.Members),
            }, default);
            script.Keep((DemoKind.PORTFOLIO, portfolio.Key), id);
            await portfolios.ChangeItemsAsync(new PortfolioItemsForm
            {
                PortfolioId = id,
                AddedProjectIds = script.IdsOf(DemoKind.PROJECT, portfolio.Projects),
                AddedPortfolioIds = script.IdsOf(DemoKind.PORTFOLIO, portfolio.Portfolios),
            }, default);
        }));
        script.ReadyAt[portfolio.Key] = thread.Last;
        foreach (DemoPortfolioField field in portfolio.Fields)
            thread.On(portfolio.Day, new DemoDeed(portfolio.By, $"add {field.Name} to {portfolio.Name}", services => AddFieldAsync(services, new FieldOfPortfolio(portfolio, field))));
    }

    private async Task AddFieldAsync(IServiceProvider services, FieldOfPortfolio adding)
    {
        IPortfolioFieldService fields = services.GetRequiredService<IPortfolioFieldService>();
        long portfolioId = script.IdOf(DemoKind.PORTFOLIO, adding.Portfolio.Key);
        long id = await fields.CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = portfolioId, Name = adding.Field.Name, Kind = adding.Field.Kind, OptionNames = adding.Field.Options ?? [] }, default);
        PortfolioDetail detail = await services.GetRequiredService<IPortfolioService>().GetPortfolioAsync(portfolioId, default);
        PortfolioFieldSummary made = detail.Fields.First(field => field.Id == id);
        foreach ((string key, JsonElement value) in adding.Field.Values)
        {
            long projectId = script.IdOf(DemoKind.PROJECT, key);
            PortfolioFieldValueForm form = new() { ItemId = detail.Projects.First(row => row.ProjectId == projectId).ItemId };
            form.Answer(made, value);
            await fields.SetValueAsync(form, default);
        }
    }

    private void WriteGoal(DemoGoal goal)
    {
        DemoThread thread = ThreadAfter(goal.Items.Select(item => item.Key));
        thread.On(goal.Day, new DemoDeed(goal.By, $"make the Goal {goal.Name}", async services =>
        {
            IGoalService goals = services.GetRequiredService<IGoalService>();
            long id = await goals.CreateGoalAsync(new NewGoalForm
            {
                Name = goal.Name,
                TeamId = goal.Team is null ? null : script.IdOf(DemoKind.TEAM, goal.Team),
                Period = PeriodOf(goal.Period),
                Visibility = goal.Visibility,
                MemberIds = script.IdsOf(DemoKind.PERSON, goal.Members),
            }, default);
            script.Keep((DemoKind.GOAL, goal.Key), id);
            if (goal.Description.Length > 0)
                await goals.DescribeAsync(new GoalDescriptionForm { GoalId = id, Description = goal.Description }, default);
        }));
        script.ReadyAt[goal.Key] = thread.Last;
        thread.On(goal.Day, new DemoDeed(goal.By, $"connect the Goal {goal.Name}", services => ConnectAsync(services, goal)));
        foreach (DemoGoalValue value in goal.Values.OrderBy(value => value.Day))
        {
            thread.On(value.Day, new DemoDeed(goal.By, $"set the value of {goal.Name}", async services =>
            {
                IGoalProgressService progress = services.GetRequiredService<IGoalProgressService>();
                long id = script.IdOf(DemoKind.GOAL, goal.Key);
                await progress.SetValueAsync(new GoalValueForm { GoalId = id, Line = (await progress.GetProgressAsync(id, default)).Line, Number = value.Number }, default);
            }));
        }

        foreach (DemoGoalUpdate update in goal.Updates.OrderBy(update => update.Day))
        {
            DemoThread posting = new(script, script.ReadyAt[goal.Key]);
            posting.On(update.Day, new DemoDeed(update.By, $"post \"{update.Title}\" on {goal.Name}", async services =>
            {
                long id = script.IdOf(DemoKind.GOAL, goal.Key);
                int line = (await services.GetRequiredService<IGoalProgressService>().GetProgressAsync(id, default)).Line;
                await services.GetRequiredService<IGoalStatusUpdateService>().PostAsync(
                    new NewGoalStatusUpdateForm { GoalId = id, Line = line, Value = update.Value, Title = update.Title, CurrentProgress = update.Progress, NextSteps = update.Next }, default);
            }));
        }
    }

    private async Task ConnectAsync(IServiceProvider services, DemoGoal goal)
    {
        long id = script.IdOf(DemoKind.GOAL, goal.Key);
        IGoalConnectionService connections = services.GetRequiredService<IGoalConnectionService>();
        foreach (DemoGoalItem item in goal.Items)
        {
            long itemId = script.IdOf(item.Kind switch
            {
                GoalItemKind.Goal => DemoKind.GOAL,
                GoalItemKind.Project => DemoKind.PROJECT,
                GoalItemKind.Portfolio => DemoKind.PORTFOLIO,
                _ => throw new ArgumentOutOfRangeException(nameof(goal), item.Kind, null),
            }, item.Key);
            await connections.ConnectAsync(new GoalItemForm { GoalId = id, Kind = item.Kind, ItemId = itemId }, default);
            if (item.Weight != 1)
                await connections.SetWeightAsync(new GoalItemWeightForm { GoalId = id, Kind = item.Kind, ItemId = itemId, Weight = item.Weight }, default);
        }

        if (goal.Measure != GoalMeasureKind.None)
        {
            await services.GetRequiredService<IGoalProgressService>()
                .SetMeasureAsync(new GoalMeasureForm { GoalId = id, Kind = goal.Measure, Unit = goal.Unit, Start = goal.Start, Target = goal.Target }, default);
        }
    }

    /// <summary>The period <paramref name="text" /> names, such as "Quarter -1" for the quarter before the reset's.</summary>
    private GoalPeriod PeriodOf(string text)
    {
        string[] words = text.Split(' ');
        GoalPeriodKind kind = Enum.Parse<GoalPeriodKind>(words[0]);
        int months = GoalYear.MonthsOf(kind);
        DateOnly day = script.Days.Today.AddMonths(int.Parse(words[1], CultureInfo.InvariantCulture) * months);
        return GoalYear.Of(day, GoalYear.DEFAULT_START_MONTH).PeriodOf(kind, (day.Month - 1) / months + 1);
    }

    private DemoThread ThreadAfter(IEnumerable<string> keys) => new(script, keys.Select(key => script.ReadyAt[key]).Append(script.Days.MomentOf(script.Data.Day + 1)).Max());

    /// <summary>A Portfolio field being added.</summary>
    private readonly record struct FieldOfPortfolio(DemoPortfolio Portfolio, DemoPortfolioField Field);
}

using System.Text.Json;
using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Demo.Data;
using Hasana.Demo.Extensions;
using Hasana.Domain.Likes;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Demo.Seeding;

/// <summary>Writes the life of every task: made, triaged, begun, talked about, reviewed and finished.</summary>
internal sealed class DemoTaskWriter(DemoScript script)
{
    private const int CREATED_BEFORE_DUE = 9;
    private const int STARTED_BEFORE_DONE = 3;

    private readonly List<DemoTaskLife> _lives = new();

    /// <summary>Writes the tasks of <paramref name="project" />, whose own scenes are written.</summary>
    public void Write(DemoProject project)
    {
        foreach (DemoTask task in project.Tasks.Concat(project.Batches.SelectMany(batch => batch.ToTasks())))
            Write(new DemoTaskLife(project, task, null), script.ReadyAt[project.Key]);
    }

    /// <summary>Writes what ties tasks together, once both ends are written.</summary>
    public void WriteLinks()
    {
        foreach (DemoTaskLife life in _lives)
        {
            foreach (string blocker in life.Task.BlockedBy)
            {
                Link(new Tie(life, blocker), services => services.GetRequiredService<IDependencyService>()
                    .SetDependencyAsync(new DependencyForm { TaskId = IdOf(life), OtherTaskId = script.IdOf(DemoKind.TASK, blocker), Direction = DependencyDirection.BlockedBy }, default));
            }

            foreach (string related in life.Task.Related)
                Link(new Tie(life, related), services => services.GetRequiredService<IRelatedTaskService>().RelateAsync(new RelateTaskForm { TaskId = IdOf(life), RelatedId = script.IdOf(DemoKind.TASK, related) }, default));

            foreach (string home in life.Task.AlsoIn)
                Link(new Tie(life, home) { Person = script.Data.Projects.First(project => project.Key == home).Owner }, services => services.GetRequiredService<ITaskHomeService>().AddHomeAsync(new AddHomeForm { TaskId = IdOf(life), ProjectId = script.IdOf(DemoKind.PROJECT, home) }, default));
        }
    }

    private long IdOf(DemoTaskLife life) => script.IdOf(DemoKind.TASK, life.Key);

    private void Link(Tie tie, Func<IServiceProvider, Task> act)
    {
        (DemoTaskLife life, string other) = tie;
        DateTimeOffset at = new[] { script.ReadyAt[life.Key], script.ReadyAt[other] }.Max();
        script.Add(at, new DemoDeed(tie.Person ?? life.Project.Owner, $"link \"{life.Task.Name}\" to \"{other}\"", act));
    }

    private void Write(DemoTaskLife life, DateTimeOffset readyAt)
    {
        DemoTask task = life.Task;
        _lives.Add(life);
        DemoThread thread = new(script, readyAt);
        int first = new[] { task.Started, task.Done, task.Due, task.Triaged }.Min() ?? 0;
        int created = task.Created ?? Math.Min(first - CREATED_BEFORE_DUE, 0);
        thread.On(created, new DemoDeed(life.Maker, $"add \"{task.Name}\"", services => MakeAsync(services, life)));
        thread.Then(new DemoDeed(life.IsSentByForm ? life.Project.Owner : life.Maker, $"fill in \"{task.Name}\"", services => FillInAsync(services, life)));
        WriteAssignment(new WrittenLife(life, thread), created);
        script.ReadyAt[life.Key] = thread.Last;
        foreach (DemoTask subtask in task.Subtasks)
            Write(new DemoTaskLife(life.Project, subtask, life), thread.Last);

        List<DemoStep> steps = StepsOf(life).OrderBy(step => step.Day).ToList();
        foreach (DemoStep step in steps)
            thread.On(step.Day, step.Deed);
    }

    /// <summary>Assigns the task: at once when its maker may, else through the team's Intake.</summary>
    private void WriteAssignment(WrittenLife written, int created)
    {
        (DemoTaskLife life, DemoThread thread) = written;
        DemoTask task = life.Task;
        string maker = !life.IsSentByForm && script.CanAssign(life.Maker, script.TeamOf(life.Project.Team)) ? life.Maker : life.Project.Owner;
        if (task is { To: null, Team: null } && !life.IsSentByForm)
        {
            if (task.Due is not null)
                thread.Then(new DemoDeed(maker, $"date \"{task.Name}\"", services => SetDueAsync(services, life)));
            return;
        }

        DemoTeam team = task.Team is { } named ? script.TeamOf(named)
            : life.IsSentByForm ? script.TeamOf(life.Project.Team)
            : script.TeamFor(task.To!, life.Project.Team);
        if (!life.IsSentByForm && task.To is not null && script.CanAssign(maker, team))
        {
            bool isDating = script.CanDispatch(maker, team);
            thread.Then(new DemoDeed(maker, $"assign \"{task.Name}\"", services => AssignAsync(services, new Assignment(life, team, task.To, isDating))));
            if (!isDating && task.Due is not null)
                thread.Then(new DemoDeed(task.To, $"date \"{task.Name}\"", services => SetDueAsync(services, life)));
            return;
        }

        if (!life.IsSentByForm)
            thread.Then(new DemoDeed(maker, $"send \"{task.Name}\" to {team.Name}", services => AssignAsync(services, new Assignment(life, team, null, false))));

        string triager = script.TriagerOf(team);
        if (task.Asked is { } asked)
        {
            thread.On(asked.Day, new DemoDeed(asked.By, $"ask about \"{task.Name}\"",
                services => services.GetRequiredService<IIntakeService>().AskRequesterAsync(new AskRequesterForm { TaskId = IdOf(life), Question = asked.Text }, default)));
        }

        if (task.Declined is { } declined)
        {
            thread.On(declined.Day, new DemoDeed(declined.By, $"decline \"{task.Name}\"",
                services => services.GetRequiredService<IIntakeService>().DeclineAsync(new DeclineForm { TaskId = IdOf(life), Reason = declined.Text }, default)));
        }

        if (task.To is not null)
            thread.On(task.Triaged ?? created + 1, new DemoDeed(triager, $"triage \"{task.Name}\"", services => AssignAsync(services, new Assignment(life, team, task.To, true))));
    }

    private async Task MakeAsync(IServiceProvider services, DemoTaskLife life)
    {
        ITaskService tasks = services.GetRequiredService<ITaskService>();
        long id;
        if (life.IsSentByForm)
            id = await new DemoFormSender(script, services).SendAsync(life.Task);
        else if (life.Parent is { } parent)
            id = await tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = IdOf(parent), Name = life.Task.Name }, default);
        else
        {
            id = await tasks.QuickAddAsync(new QuickAddForm
            {
                ProjectId = script.IdOf(DemoKind.PROJECT, life.Project.Key),
                SectionId = life.Task.Section is { } section ? script.IdOf(DemoKind.SECTION, $"{life.Project.Key}/{section}") : null,
                Name = life.Task.Name,
            }, default);
        }

        script.Keep((DemoKind.TASK, life.Key), id);
    }

    private async Task FillInAsync(IServiceProvider services, DemoTaskLife life)
    {
        DemoTask task = life.Task;
        long id = IdOf(life);
        ITaskService tasks = services.GetRequiredService<ITaskService>();
        if (task.Description is { } description)
            await tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = id, Description = description }, default);
        if (task.IsMilestone)
            await tasks.SetMilestoneAsync(new MilestoneForm { TaskId = id, IsMilestone = true }, default);
        if (task.Requested is { } requested)
            await tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = id, Date = script.Days.DateOf(requested) }, default);

        ITagService tags = services.GetRequiredService<ITagService>();
        foreach (string tag in task.Tags)
            await tags.AddTagAsync(new AddTagForm { TaskId = id, TagId = script.IdOf(DemoKind.TAG, $"{life.Project.Key}/{tag}") }, default);

        if (task.Fields.Count > 0)
        {
            ICustomFieldService fields = services.GetRequiredService<ICustomFieldService>();
            IReadOnlyList<CustomFieldSummary> known = await fields.GetProjectFieldsAsync(script.IdOf(DemoKind.PROJECT, life.Project.Key), default);
            foreach ((string name, JsonElement value) in task.Fields)
            {
                SetFieldValueForm answer = new() { TaskId = id };
                answer.Answer(known.FirstOrDefault(field => field.Name == name) ?? throw new InvalidOperationException($"The project has no field {name}."), value);
                await fields.SetFieldValueAsync(answer, default);
            }
        }

        foreach ((string name, string url) in task.Links)
            await services.GetRequiredService<IAttachmentService>().AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { TaskId = id }, Url = url, Name = name }, default);
    }

    private Task<AssignmentChangeResult> AssignAsync(IServiceProvider services, Assignment assignment) => services.GetRequiredService<ITaskService>().AssignTaskAsync(new AssignTaskForm
    {
        TaskId = IdOf(assignment.Life),
        TeamId = script.IdOf(DemoKind.TEAM, assignment.Team.Key),
        PersonId = assignment.Person is null ? null : script.IdOf(DemoKind.PERSON, assignment.Person),
        DueDate = assignment is { IsDating: true, Life.Task.Due: { } due } ? script.Days.DateOf(due) : null,
    }, default);

    private Task<DateChangeResult> SetDueAsync(IServiceProvider services, DemoTaskLife life) =>
        services.GetRequiredService<ITaskDateService>().ChangeDatesAsync(ChangeDatesForm.ForDueDate(IdOf(life), script.Days.DateOf(life.Task.Due!.Value)), default);

    /// <summary>What happens to the task once somebody has it, in any order.</summary>
    private IEnumerable<DemoStep> StepsOf(DemoTaskLife life)
    {
        DemoTask task = life.Task;
        string worker = task.To ?? life.Maker;
        int? started = task.Started ?? task.Review?.Day - 1 ?? task.Done - STARTED_BEFORE_DONE;
        if (task.From is { } from)
        {
            yield return new DemoStep(started ?? int.MinValue / 2, new DemoDeed(worker, $"plan the start of \"{task.Name}\"",
                services => services.GetRequiredService<ITaskDateService>().ChangeDatesAsync(ChangeDatesForm.ForStartDate(IdOf(life), script.Days.DateOf(from)), default)));
        }

        if (started is { } startedOn && !task.IsMilestone && task.Declined is null)
            yield return new DemoStep(startedOn, new DemoDeed(worker, $"begin \"{task.Name}\"", services => SetStatusAsync(services, new StatusStep(life, WorkStatus.InProgress))));

        if (task.Repeat is { } repeat)
        {
            yield return new DemoStep(started ?? int.MinValue / 2, new DemoDeed(worker, $"repeat \"{task.Name}\"", services => services.GetRequiredService<ITaskService>().ChangeRepeatAsync(
                new RepeatForm { TaskId = IdOf(life), Kind = repeat.Kind, Unit = repeat.Unit, Interval = repeat.Interval, Weekdays = repeat.Weekdays }, default)));
        }

        foreach (DemoDateMove move in task.Moves)
        {
            yield return new DemoStep(move.Day, new DemoDeed(worker, $"move \"{task.Name}\"", services => services.GetRequiredService<ITaskDateService>()
                .ChangeDatesAsync(new ChangeDatesForm { TaskId = IdOf(life), Due = new DateUpdate(script.Days.DateOf(move.To)), ReasonText = move.Reason }, default)));
        }

        foreach (DemoNote comment in task.Comments)
            yield return new DemoStep(comment.Day, new DemoDeed(comment.By, $"comment on \"{task.Name}\"", services => CommentAsync(services, new CommentStep(life, comment))));

        foreach (string words in task.Pictures)
            yield return new DemoStep((task.Review?.Day ?? task.Done ?? 0) - 1, new DemoDeed(worker, $"attach a picture to \"{task.Name}\"", services => AttachAsync(services, new PictureStep(life, words))));

        foreach (DemoStep step in ReviewStepsOf(life).Concat(DecisionStepsOf(life)))
            yield return step;

        if (task.Done is { } done && task.Review?.Verdicts is not [.., { Verdict: Verdict.Approve }])
            yield return new DemoStep(done, new DemoDeed(worker, $"finish \"{task.Name}\"", services => SetStatusAsync(services, new StatusStep(life, WorkStatus.Done))));

        int last = task.Done ?? (task.Review is { Verdicts: [.., { } verdict] } ? verdict.Day : 0);
        foreach (string person in task.Likes)
        {
            yield return new DemoStep(last, new DemoDeed(person, $"like \"{task.Name}\"",
                services => services.GetRequiredService<ILikeService>().SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = IdOf(life), IsLiked = true }, default)));
        }

        if (task.Praise is { } praise)
        {
            yield return new DemoStep(praise.Day, new DemoDeed(praise.By, $"appreciate \"{task.Name}\"",
                services => services.GetRequiredService<IAppreciationService>().GiveAppreciationAsync(new AppreciationForm { TaskId = IdOf(life), Celebration = praise.Kind }, default)));
        }
    }

    private IEnumerable<DemoStep> ReviewStepsOf(DemoTaskLife life)
    {
        if (life.Task.Review is not { } review)
            yield break;

        string worker = life.Task.To!;
        yield return new DemoStep(review.Day, new DemoDeed(worker, $"ask for the review of \"{life.Task.Name}\"", services => AskReviewAsync(services, life)));
        foreach (DemoVerdict verdict in review.Verdicts)
        {
            yield return new DemoStep(verdict.Day, new DemoDeed(verdict.By, $"review \"{life.Task.Name}\"", async services =>
            {
                DeliverableView deliverable = await DeliverableOfAsync(services, life);
                ReviewRoundView round = deliverable.Rounds.MaxBy(item => item.Number)!;
                await services.GetRequiredService<IReviewService>().GiveVerdictAsync(new VerdictForm
                {
                    TaskId = IdOf(life),
                    DeliverableId = deliverable.Id,
                    Round = round.Number,
                    Revision = round.Revision,
                    Verdict = verdict.Verdict,
                    Comment = verdict.Comment,
                }, default);
            }));
            if (verdict.Resubmitted is { } resubmitted)
            {
                yield return new DemoStep(resubmitted, new DemoDeed(worker, $"send \"{life.Task.Name}\" in again", async services => await services.GetRequiredService<IReviewService>().ResubmitAsync(
                    new ResubmitForm { TaskId = IdOf(life), DeliverableId = (await DeliverableOfAsync(services, life)).Id, Link = review.Link.Length == 0 ? null : review.Link }, default)));
            }
        }
    }

    private IEnumerable<DemoStep> DecisionStepsOf(DemoTaskLife life)
    {
        if (life.Task.Decision is not { } decision)
            yield break;

        yield return new DemoStep(decision.Day, new DemoDeed(life.Task.To, $"ask for a decision on \"{life.Task.Name}\"", services => services.GetRequiredService<IDecisionRequestService>().AskAsync(new DecisionRequestForm
        {
            TaskId = IdOf(life),
            Question = decision.Question,
            DeciderId = script.IdOf(DemoKind.PERSON, decision.Decider),
            IsRequired = true,
            Options = decision.Options.Select(option => new DecisionOptionForm { Name = option.Key, TradeOff = option.Value }).ToList(),
        }, default)));
        if (decision.Answered is not { } answered)
            yield break;

        yield return new DemoStep(answered, new DemoDeed(decision.Decider, $"decide on \"{life.Task.Name}\"", async services =>
        {
            TaskDetail detail = await services.GetRequiredService<ITaskService>().GetTaskAsync(IdOf(life), default);
            DecisionRequestView request = detail.DecisionRequests!.Last();
            await services.GetRequiredService<IDecisionRequestService>().DecideAsync(new DecideForm
            {
                TaskId = IdOf(life),
                DecisionRequestId = request.Id,
                Version = request.Version,
                Outcome = decision.Picked is null ? DecisionOutcome.Answered : DecisionOutcome.OptionPicked,
                OptionId = decision.Picked is null ? null : request.Rounds.MaxBy(round => round.Number)!.Options.First(option => option.Name == decision.Picked).Id,
                Answer = decision.Answer,
            }, default);
        }));
    }

    private async Task AskReviewAsync(IServiceProvider services, DemoTaskLife life)
    {
        DemoReview review = life.Task.Review!;
        IReviewService reviews = services.GetRequiredService<IReviewService>();
        DeliverableForm deliverable = new() { Name = review.Name, Link = review.Link, Rule = review.Rule, ReviewerIds = script.IdsOf(DemoKind.PERSON, review.Reviewers) };
        if (review.Link.Length > 0)
            deliverable.KindId = (await reviews.GetRequestOptionsAsync(IdOf(life), default)).Kinds.First(kind => kind.Carries == DeliverableCarries.Link).Id;

        await reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = IdOf(life), Deliverables = [deliverable] }, default);
    }

    private async Task<DeliverableView> DeliverableOfAsync(IServiceProvider services, DemoTaskLife life) =>
        (await services.GetRequiredService<ITaskService>().GetTaskAsync(IdOf(life), default)).Review!.Deliverables[0];

    private Task<StatusChangeResult> SetStatusAsync(IServiceProvider services, StatusStep step) =>
        services.GetRequiredService<ITaskService>().SetStatusAsync(new TaskStatusForm { TaskId = IdOf(step.Life), Status = step.Status }, default);

    private async Task CommentAsync(IServiceProvider services, CommentStep step)
    {
        long id = await services.GetRequiredService<ICommentService>().AddCommentAsync(new NewCommentForm { TaskId = IdOf(step.Life), Body = step.Comment.Text }, default);
        DemoActor actor = services.GetRequiredService<DemoActor>();
        foreach (string person in step.Comment.Likes)
        {
            actor.PersonId = script.IdOf(DemoKind.PERSON, person);
            await services.GetRequiredService<ILikeService>().SetLikeAsync(new LikeForm { Kind = LikedKind.Comment, ItemId = id, IsLiked = true }, default);
        }
    }

    private async Task AttachAsync(IServiceProvider services, PictureStep step)
    {
        using MemoryStream picture = DemoPicture.Draw(step.Words);
        await services.GetRequiredService<IAttachmentContentService>().AddAsync(new NewAttachment(new AttachmentPlace { TaskId = IdOf(step.Life) }, $"{step.Words}.png", picture, picture.Length), default);
    }

    private readonly record struct Assignment(DemoTaskLife Life, DemoTeam Team, string? Person, bool IsDating);

    private readonly record struct CommentStep(DemoTaskLife Life, DemoNote Comment);

    private readonly record struct DemoStep(int Day, DemoDeed Deed);

    private readonly record struct PictureStep(DemoTaskLife Life, string Words);

    private readonly record struct StatusStep(DemoTaskLife Life, WorkStatus Status);

    /// <summary>What ties a task to the task or project <paramref name="Other" />.</summary>
    private readonly record struct Tie(DemoTaskLife Life, string Other)
    {
        /// <summary>Who ties them; null for the owner of the task's project.</summary>
        public string? Person { get; init; }
    }

    private readonly record struct WrittenLife(DemoTaskLife Life, DemoThread Thread);
}

/// <summary>A task of the demo in its project, under <paramref name="Parent" /> when it is a subtask.</summary>
internal sealed record DemoTaskLife(DemoProject Project, DemoTask Task, DemoTaskLife? Parent)
{
    public string Key => Task.Key ?? Task.Name;

    /// <summary>Who adds the task.</summary>
    public string Maker => Task.By ?? Parent?.Task.To ?? Project.Owner;

    public bool IsSentByForm => Task.Form is not null;
}

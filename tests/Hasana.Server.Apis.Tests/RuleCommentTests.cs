using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a comment a Rule adds says, whom it mentions and who may delete it.</summary>
public sealed class RuleCommentTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task A_comment_is_the_rule_s_and_mentions_chosen_people_and_teams_and_those_who_are_something_to_the_task()
    {
        await Rules.MakeAsync(("Tell all", RuleCast.Gets(WorkStatus.InProgress)),
            RuleCast.Say($"Ready for {Mention(Cast.Omar)} and [x](hasana:team/{Cast.StudioId})", RuleRoles.Assignee | RuleRoles.Requester | RuleRoles.SetOffBy));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Sami.AssignAsync(task, Cast.Dina.Id);

        await SetOffAsync(task);

        CommentView comment = Assert.Single(await Of(Cast.Mona).GetCommentsAsync(task, Ct));
        Assert.Equal((ActorKind.Rule, "Tell all"), (comment.Author.Kind, comment.Author.Name));
        foreach (string name in new[] { "Dina Saleh", "Mona Al-Saud", "Omar Haddad", "Studio" })
            Assert.Contains(name, comment.BodyHtml, StringComparison.Ordinal);

        foreach (TestWorkspace.Member mentioned in new[] { Cast.Dina, Cast.Mona, Cast.Omar })
            Assert.Contains(await Rules.InboxAsync(mentioned, task), row => row.Item.Kind == NoticeKind.MentionedYou && row.Item.Actor.Name == "Tell all");

        Assert.Equal(NoticeKind.MentionedYourTeam, Assert.Single(await Rules.InboxAsync(Cast.Lina, task)).Item.Kind);
    }

    [Fact]
    public async Task Those_who_are_nothing_to_the_task_are_left_out_and_with_nobody_at_all_the_comment_is_added_and_the_run_notes_it()
    {
        long whole = await Rules.MakeAsync(("Assignee and starter", RuleCast.Added), RuleCast.Say("Hello", RuleRoles.Assignee | RuleRoles.SetOffBy), RuleCast.Say("Alone", RuleRoles.Assignee));

        long task = await AddAsync("Sketch");

        Assert.Equal([(false, null, null), (false, null, RuleRunNote.NobodyMentioned)], await OutcomesAsync(whole));
        IReadOnlyList<CommentView> comments = await Of(Cast.Mona).GetCommentsAsync(task, Ct);
        Assert.Contains("Mona Al-Saud", Assert.Single(comments, comment => comment.BodyHtml.Contains("Hello", StringComparison.Ordinal)).BodyHtml, StringComparison.Ordinal);
        Assert.Equal("<p dir=\"ltr\">Alone</p>", Assert.Single(comments, comment => comment.BodyHtml.Contains("Alone", StringComparison.Ordinal)).BodyHtml.Trim());
    }

    [Fact]
    public async Task A_comment_that_shows_no_words_is_skipped_when_there_is_nobody_to_mention()
    {
        long rule = await Rules.MakeAsync(("Tell", RuleCast.Added), RuleCast.Say("-", RuleRoles.Assignee));

        long task = await AddAsync("Sketch");

        Assert.Equal([(true, Refusal.RuleNobodyToMention, null)], await OutcomesAsync(rule));
        Assert.Empty(await Of(Cast.Mona).GetCommentsAsync(task, Ct));
    }

    [Fact]
    public async Task A_comment_whose_text_mentions_someone_is_added_without_those_who_are_not_there()
    {
        long rule = await Rules.MakeAsync(("Tell", RuleCast.Added), RuleCast.Say($"See {Mention(Cast.Omar)}", RuleRoles.Assignee), RuleCast.Say($"[x](hasana:team/{Cast.StudioId})", RuleRoles.Assignee));

        long task = await AddAsync("Sketch");

        Assert.Equal([(false, null, null), (false, null, null)], await OutcomesAsync(rule));
        Assert.Equal(2, (await Of(Cast.Mona).GetCommentsAsync(task, Ct)).Count);
        Assert.Equal(NoticeKind.MentionedYou, Assert.Single(await Rules.InboxAsync(Cast.Omar, task)).Item.Kind);
    }

    [Fact]
    public async Task A_comment_tells_only_those_it_mentions_and_not_the_assignee_the_Requester_or_the_Followers()
    {
        await Rules.MakeAsync(("Tell Omar", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Say($"See {Mention(Cast.Omar)}"));
        long task = await Rules.LandAsync("Sketch");
        await Cast.Sami.AcceptAsync(task, Cast.Dina.Id);
        await Cast.Workspace.Server.Api<IFollowerService>(Cast.Lina.Browser).FollowTaskAsync(task, Ct);

        await SetOffAsync(task);

        Assert.Single(await Of(Cast.Mona).GetCommentsAsync(task, Ct));
        Assert.Equal(NoticeKind.MentionedYou, Assert.Single(await Rules.InboxAsync(Cast.Omar, task)).Item.Kind);
        foreach (TestWorkspace.Member concerned in new[] { Cast.Dina, Cast.Mona, Cast.Lina })
            Assert.DoesNotContain(await Rules.InboxAsync(concerned, task), row => row.Item.Kind is NoticeKind.TaskCommented or NoticeKind.MentionedYou);
    }

    [Fact]
    public async Task A_task_reassigned_as_the_comment_is_added_mentions_only_the_new_assignee()
    {
        await Rules.MakeAsync(("Tell", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Say("Yours", RuleRoles.Assignee));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Sami.AssignAsync(task, Cast.Dina.Id);
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        await using IDbContextTransaction reassignment = await db.Database.BeginTransactionAsync(Ct);
        await db.Tasks.Where(row => row.Id == task).ExecuteUpdateAsync(set => set.SetProperty(row => row.AssigneeId, Cast.Omar.Id), Ct);

        Task run = Rules.RunAsync();
        await Cast.Workspace.Server.WaitForBlockedAsync(1).WaitAsync(TimeSpan.FromSeconds(8), Ct);
        await reassignment.CommitAsync(Ct);
        await run;

        string comment = Assert.Single(await Of(Cast.Mona).GetCommentsAsync(task, Ct)).BodyHtml;
        Assert.Contains("Omar Haddad", comment, StringComparison.Ordinal);
        Assert.DoesNotContain("Dina Saleh", comment, StringComparison.Ordinal);
        Assert.Contains(await Rules.InboxAsync(Cast.Omar, task), row => row.Item.Kind == NoticeKind.MentionedYou);
        Assert.DoesNotContain(await Rules.InboxAsync(Cast.Dina, task), row => row.Item.Kind == NoticeKind.MentionedYou);
    }

    [Fact]
    public async Task Any_member_of_the_project_s_team_deletes_and_restores_a_rule_s_comment_and_nobody_else_does()
    {
        await Rules.MakeAsync(("Greet", RuleCast.Added), RuleCast.Say("Hello"));
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.ArtId, TeamRole.Guest));
        long task = await AddAsync("Sketch");
        long comment = Assert.Single(await Of(Cast.Dina).GetCommentsAsync(task, Ct)).Id;

        foreach (TestWorkspace.Member outsider in new[] { Cast.Omar, guest })
        {
            Assert.False(Assert.Single(await Of(outsider).GetCommentsAsync(task, Ct)).IsOwn);
            await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Of(outsider).DeleteCommentAsync(comment, Ct));
        }

        await Of(Cast.Dina).DeleteCommentAsync(comment, Ct);
        Assert.Equal((true, true), Assert.Single((await Of(Cast.Mona).GetCommentsAsync(task, Ct)).Select(view => (view.IsDeleted, view.IsOwn))));
        Assert.Empty(await Of(Cast.Omar).GetCommentsAsync(task, Ct));

        await Of(Cast.Mona).RestoreCommentAsync(comment, Ct);
        Assert.False(Assert.Single(await Of(Cast.Omar).GetCommentsAsync(task, Ct)).IsDeleted);
    }

    [Fact]
    public async Task A_rule_s_comment_does_not_answer_a_question_to_the_Requester()
    {
        await Rules.MakeAsync(("Chase", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Say("Any news?", RuleRoles.Requester | RuleRoles.SetOffBy));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        await Cast.Workspace.Server.Api<IIntakeService>(Cast.Sami.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = task, Question = "Which size?" }, Ct);

        await SetOffAsync(task);

        Assert.Contains(await Of(Cast.Mona).GetCommentsAsync(task, Ct), comment => comment.Author.Kind == ActorKind.Rule);
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        Assert.Equal(Cast.Sami.Id, (await db.Tasks.SingleAsync(row => row.Id == task, Ct)).QuestionAskedById);
    }

    [Fact]
    public async Task A_rule_of_a_project_the_reader_may_not_see_is_not_named()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Rules.MakeAsync(Cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = "Leak nothing", Trigger = RuleCast.Added, Actions = [RuleCast.Say($"See {Mention(Cast.Omar)}")] });
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await Rules.RunAsync();

        CommentView seen = Assert.Single(await Of(Cast.Omar).GetCommentsAsync(task, Ct));
        Assert.Equal((ActorKind.Rule, false, string.Empty), (seen.Author.Kind, seen.Author.IsNamed, seen.Author.Name));
        Application.Inbox.InboxItemView told = Assert.Single(await Rules.InboxAsync(Cast.Omar, task)).Item;
        Assert.False(told.Actor.IsNamed);
        Assert.StartsWith("A rule", told.Text, StringComparison.Ordinal);
        Assert.Equal("Leak nothing", Assert.Single(await Of(Cast.Mona).GetCommentsAsync(task, Ct)).Author.Name);
    }

    [Fact]
    public async Task What_the_comment_says_is_read_back_with_its_names_and_too_long_a_one_is_refused()
    {
        await Rules.MakeAsync(("Tell Omar", RuleCast.Added), RuleCast.Say($"See {Mention(Cast.Omar)}", RuleRoles.Requester));

        ProjectRules rules = await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct);

        RuleEffect saved = Assert.Single(Assert.Single(rules.Rules).Actions);
        Assert.Equal(($"See [@Omar Haddad](hasana:person/{Cast.Omar.Id})", RuleRoles.Requester), (saved.Comment, saved.Roles));
        Assert.Equal(new RuleCommentExcerpt(saved.Comment!, "See @Omar Haddad"), Assert.Single(rules.Choices.Comments));
        await RefusedAsync(Refusal.RuleCommentTooLong, RuleCast.Say(new string('a', RuleEffect.MAX_COMMENT_LENGTH + 1)));
        await RefusedAsync(Refusal.IncompleteRule, RuleCast.Say("  "));
    }

    [Theory]
    [InlineData("-")]
    [InlineData(">")]
    public async Task A_comment_that_shows_nothing_is_refused_unless_it_mentions_roles(string comment)
    {
        await RefusedAsync(Refusal.IncompleteRule, RuleCast.Say(comment));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeInIntakeAsync(("Refused", RuleCast.Lands()), RuleCast.Ask(comment)));

        await Rules.MakeAsync(("Tell the requester", RuleCast.Added), RuleCast.Say(comment, RuleRoles.Requester));

        Assert.Equal(["Tell the requester"], (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules.Select(rule => rule.Name));
    }

    private static string Mention(TestWorkspace.Member member) => $"[@x](hasana:person/{member.Id})";

    private Task RefusedAsync(Refusal expected, RuleActionForm action) => TestWorkspace.AssertRefusedAsync(expected, () => Rules.MakeAsync(("Refused", RuleCast.Added), action));

    private ICommentService Of(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ICommentService>(member.Browser);

    /// <summary>What became of each action in the only run of the Rule, as Mona reads it.</summary>
    private async Task<IReadOnlyList<(bool IsSkipped, Refusal? SkippedFor, RuleRunNote? Note)>> OutcomesAsync(long ruleId) =>
        Assert.Single((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs).Actions.Select(action => (action.IsSkipped, action.SkippedFor, action.Note)).ToList();

    private async Task SetOffAsync(long taskId)
    {
        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();
    }
}

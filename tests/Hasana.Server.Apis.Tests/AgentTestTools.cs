using System.ComponentModel;
using Hasana.Application.Comments;
using Hasana.Application.Goals;
using Hasana.Application.SavedSearches;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Tools only a test server has, which change things as any tool that is not marked read only may, to test what every
///     tool call passes.
/// </summary>
[McpServerToolType]
internal sealed class AgentTestTools(ITaskService tasks, ICommentService comments, ISavedSearchService savedSearches, IGoalService goals)
{
    /// <summary>Configuration for a server that serves HTTP without running the background workers and has these tools.</summary>
    public static void ConfigureWebOnly(IWebHostBuilder builder)
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddMcpServer().WithTools<AgentTestTools>());
    }

    [McpServerTool(Name = "test_assign")]
    public Task AssignAsync(long taskId, long personId, CancellationToken cancellationToken) =>
        tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId }, cancellationToken);

    [McpServerTool(Name = "test_describe", ReadOnly = false)]
    [Description("Saves a task's description over the one it has now.")]
    public async Task DescribeAsync(long taskId, string description, CancellationToken cancellationToken) =>
        await tasks.DescribeTaskAsync(new TaskDescriptionForm
        {
            TaskId = taskId,
            Description = description,
            PreviousDescription = (await tasks.GetTaskAsync(taskId, cancellationToken)).Description,
        }, cancellationToken);

    [McpServerTool(Name = "test_comment", ReadOnly = false)]
    [Description("Comments on a task.")]
    public Task<long> CommentAsync(long taskId, string body, CancellationToken cancellationToken) =>
        comments.AddCommentAsync(new NewCommentForm { TaskId = taskId, Body = body }, cancellationToken);

    [McpServerTool(Name = "test_save_search", ReadOnly = false)]
    [Description("Saves a search under a name.")]
    public Task<long> SaveSearchAsync(string name, string text, CancellationToken cancellationToken) =>
        savedSearches.SaveSearchAsync(new NewSavedSearchForm { Name = name, Content = new SavedSearchContent { Text = text } }, cancellationToken);

    [McpServerTool(Name = "test_make_goal", ReadOnly = false)]
    [Description("Makes an Organisation goal.")]
    public Task<long> MakeGoalAsync(string name, CancellationToken cancellationToken) =>
        goals.CreateGoalAsync(new NewGoalForm { Name = name, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)) }, cancellationToken);

    [McpServerTool(Name = "test_rename_goal", ReadOnly = false)]
    [Description("Renames a goal.")]
    public Task RenameGoalAsync(long goalId, string name, CancellationToken cancellationToken) =>
        goals.RenameAsync(new GoalNameForm { GoalId = goalId, Name = name }, cancellationToken);
}

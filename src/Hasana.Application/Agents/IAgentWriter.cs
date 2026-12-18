namespace Hasana.Application.Agents;

/// <summary>What an agent does that takes several steps of the Application services; each step is the person's, on the server only.</summary>
public interface IAgentWriter
{
    /// <summary>Creates a task as the person could in the app, and answers its id.</summary>
    Task<long> CreateTaskAsync(NewAgentTask task, CancellationToken cancellationToken);

    /// <summary>Creates subtasks in the order sent, and answers their ids in that order.</summary>
    Task<IReadOnlyList<long>> CreateSubtasksAsync(NewAgentSubtasks subtasks, CancellationToken cancellationToken);

    /// <summary>Moves a subtask to a section and a place in it.</summary>
    Task MoveSubtaskAsync(AgentSubtaskMove move, CancellationToken cancellationToken);

    /// <summary>Changes what the update names of a task, each as the app would.</summary>
    Task UpdateTaskAsync(AgentTaskUpdate update, CancellationToken cancellationToken);

    /// <summary>Adds a comment with its files and links, and answers its id.</summary>
    Task<long> AddCommentAsync(NewAgentComment comment, CancellationToken cancellationToken);

    /// <summary>Attaches files and links to a task or a waiting round of one of its reviews.</summary>
    Task AddAttachmentsAsync(NewAgentAttachments attachments, CancellationToken cancellationToken);
}

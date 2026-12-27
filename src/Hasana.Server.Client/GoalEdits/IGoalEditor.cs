using Hasana.Application.Goals;

namespace Hasana.Server.Client.GoalEdits;

/// <summary>Sends the changes a person makes to goals in place.</summary>
public interface IGoalEditor
{
    /// <summary>Makes <paramref name="edit" />, an edit to a status by posting a Status update with a title of its own; refuses as the change it asks for does.</summary>
    Task SendAsync(GoalEditBase edit);
}

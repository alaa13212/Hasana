using Hasana.Application.Projects;

namespace Hasana.Server.Client.ProjectEdits;

/// <summary>Sends the changes a person makes to a project in place.</summary>
public interface IProjectEditor
{
    /// <summary>Sends <paramref name="edit" />; a status goes out as a short Status update, which leaves the one the person is still writing alone.</summary>
    Task SendAsync(ProjectEditBase edit);
}

using Hasana.Domain.Projects;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectCompletion(IProjectActivityLog activity, IChangeActor actor, TimeProvider clock) : IProjectCompletion
{
    public void Set(Project project, bool isCompleted)
    {
        if (project.IsCompleted == isCompleted)
            return;

        if (isCompleted)
            project.Complete(actor.RequirePersonId(), clock.GetUtcNow());
        else
            project.Reopen();

        activity.Record(project.Id, new ProjectActivityChange(isCompleted ? ProjectActivityKind.Completed : ProjectActivityKind.Reopened));
    }
}

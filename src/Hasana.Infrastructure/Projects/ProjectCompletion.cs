using Hasana.Domain.Projects;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectCompletion(IProjectActivityLog activity, IPastTargetFinishes pastTargetFinishes, IChangeActor actor, TimeProvider clock) : IProjectCompletion
{
    public void Complete(Project project)
    {
        if (project.IsCompleted)
            return;

        project.Complete(actor.RequirePersonId(), clock.GetUtcNow());
        activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.Completed));
    }

    public async Task ReopenAsync(Project project, CancellationToken cancellationToken)
    {
        if (!project.IsCompleted)
            return;

        project.Reopen(clock.GetUtcNow());
        activity.Record(project.Id, new ProjectActivityChange(ProjectActivityKind.Reopened));
        await pastTargetFinishes.TellIfChangedPastAsync(project, cancellationToken);
    }
}

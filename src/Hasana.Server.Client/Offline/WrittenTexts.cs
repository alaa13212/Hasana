using System.Diagnostics;
using Hasana.Application.Goals;
using Hasana.Application.PrivateNotes;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Server.Client.Descriptions;

namespace Hasana.Server.Client.Offline;

internal sealed class WrittenTexts(
    ITaskService tasks,
    IProjectOverviewService projects,
    IGoalService goals,
    IProjectTemplateService projectTemplates,
    ITaskTemplateService taskTemplates,
    IPrivateNoteService notes) : IWrittenTexts
{
    public Task<SavedDescription> SaveAsync(UnsentPlace place, DescriptionSave save) => place.Kind switch
    {
        UnsentKind.TaskDescription => tasks.DescribeTaskAsync(
            new TaskDescriptionForm { TaskId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over, StartedFrom = save.StartedFrom }, CancellationToken.None),
        UnsentKind.ProjectDescription => projects.DescribeProjectAsync(
            new ProjectDescriptionForm { ProjectId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over, StartedFrom = save.StartedFrom }, CancellationToken.None),
        UnsentKind.GoalDescription => goals.DescribeAsync(
            new GoalDescriptionForm { GoalId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over, StartedFrom = save.StartedFrom }, CancellationToken.None),
        UnsentKind.ProjectTemplateDescription => projectTemplates.DescribeTemplateAsync(
            new ProjectTemplateDescriptionForm { TemplateId = place.ItemId, Description = save.Text, Turn = save.Turn, Over = save.Over, StartedFrom = save.StartedFrom }, CancellationToken.None),
        UnsentKind.TemplateTaskDescription => taskTemplates.DescribeTaskAsync(
            new TemplateTaskDescriptionForm { TemplateId = place.HolderId, TemplateTaskId = place.ItemId, Description = save.Text, Turn = save.Turn, Over = save.Over, StartedFrom = save.StartedFrom }, CancellationToken.None),
        UnsentKind.PrivateNoteText => notes.DescribeNoteAsync(new PrivateNoteTextForm { NoteId = place.ItemId, Description = save.Text, Turn = save.Turn }, CancellationToken.None),
        UnsentKind.PrivateNoteTitle => notes.RenameNoteAsync(new PrivateNoteTitleForm { NoteId = place.ItemId, Title = save.Text, Turn = save.Turn }, CancellationToken.None),
        _ => throw new UnreachableException(),
    };

    public async Task<SavedDescription> ReadAsync(UnsentPlace place)
    {
        switch (place.Kind)
        {
            case UnsentKind.TaskDescription:
                TaskDetail task = await tasks.GetTaskAsync(place.ItemId, CancellationToken.None);
                return SavedDescription.From(task);
            case UnsentKind.ProjectDescription:
                ProjectOverview project = await projects.GetOverviewAsync(place.ItemId, CancellationToken.None);
                return SavedDescription.From(project);
            case UnsentKind.GoalDescription:
                GoalDetail goal = await goals.GetGoalAsync(place.ItemId, CancellationToken.None);
                return SavedDescription.From(goal);
            case UnsentKind.ProjectTemplateDescription:
                ProjectTemplateDetail template = await projectTemplates.GetTemplateAsync(place.ItemId, CancellationToken.None);
                return SavedDescription.From(template);
            case UnsentKind.TemplateTaskDescription:
                TemplateTaskView made = (await taskTemplates.GetTemplateAsync(place.HolderId, CancellationToken.None)).Tasks.Single(listed => listed.Id == place.ItemId);
                return SavedDescription.From(made);
            default:
                throw new UnreachableException();
        }
    }
}

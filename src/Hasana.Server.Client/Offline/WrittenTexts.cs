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
            new TaskDescriptionForm { TaskId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over }, CancellationToken.None),
        UnsentKind.ProjectDescription => projects.DescribeProjectAsync(
            new ProjectDescriptionForm { ProjectId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over }, CancellationToken.None),
        UnsentKind.GoalDescription => goals.DescribeAsync(
            new GoalDescriptionForm { GoalId = place.ItemId, Description = save.Text, IsLeaving = save.IsLeaving, Turn = save.Turn, Over = save.Over }, CancellationToken.None),
        UnsentKind.ProjectTemplateDescription => projectTemplates.DescribeTemplateAsync(
            new ProjectTemplateDescriptionForm { TemplateId = place.ItemId, Description = save.Text, Turn = save.Turn, Over = save.Over }, CancellationToken.None),
        UnsentKind.TemplateTaskDescription => taskTemplates.DescribeTaskAsync(
            new TemplateTaskDescriptionForm { TemplateId = place.HolderId, TemplateTaskId = place.ItemId, Description = save.Text, Turn = save.Turn, Over = save.Over }, CancellationToken.None),
        UnsentKind.PrivateNoteText => notes.DescribeNoteAsync(new PrivateNoteTextForm { NoteId = place.ItemId, Description = save.Text, Turn = save.Turn }, CancellationToken.None),
        UnsentKind.PrivateNoteTitle => RenameNoteAsync(place.ItemId, save),
        _ => throw new UnreachableException(),
    };

    public async Task<SavedDescription> ReadAsync(UnsentPlace place)
    {
        switch (place.Kind)
        {
            case UnsentKind.TaskDescription:
                TaskDetail task = await tasks.GetTaskAsync(place.ItemId, CancellationToken.None);
                return new SavedDescription(task.Description, task.DescriptionHtml, task.DescriptionVersion);
            case UnsentKind.ProjectDescription:
                ProjectOverview project = await projects.GetOverviewAsync(place.ItemId, CancellationToken.None);
                return new SavedDescription(project.Description, project.DescriptionHtml, project.DescriptionVersion);
            case UnsentKind.GoalDescription:
                GoalDetail goal = await goals.GetGoalAsync(place.ItemId, CancellationToken.None);
                return new SavedDescription(goal.Description, goal.DescriptionHtml, goal.DescriptionVersion);
            case UnsentKind.ProjectTemplateDescription:
                ProjectTemplateDetail template = await projectTemplates.GetTemplateAsync(place.ItemId, CancellationToken.None);
                return new SavedDescription(template.Description, template.DescriptionHtml, template.DescriptionVersion);
            case UnsentKind.TemplateTaskDescription:
                TemplateTaskView made = (await taskTemplates.GetTemplateAsync(place.HolderId, CancellationToken.None)).Tasks.Single(listed => listed.Id == place.ItemId);
                return new SavedDescription(made.Description, made.DescriptionHtml, made.DescriptionVersion);
            default:
                throw new UnreachableException();
        }
    }

    private async Task<SavedDescription> RenameNoteAsync(long noteId, DescriptionSave save)
    {
        int version = await notes.RenameNoteAsync(new PrivateNoteTitleForm { NoteId = noteId, Title = save.Text, Turn = save.Turn }, CancellationToken.None);
        return new SavedDescription(save.Text, string.Empty, version);
    }
}

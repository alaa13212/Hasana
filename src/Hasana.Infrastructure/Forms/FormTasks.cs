using Hasana.Application.Forms;
using Hasana.Domain.Activity;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Forms;

internal sealed class FormTasks(
    HasanaDbContext db,
    IWorkChanges changes,
    INewTasks newTasks,
    ITaskHands hands,
    IMarkdownText markdownText) : IFormTasks
{
    public async Task<long> MakeAsync(Form form, FormFilling filling, CancellationToken cancellationToken)
    {
        string name = filling.AnswerFor(FormAnswerPlace.Name)!.Line.ReplaceLineEndings(" ").Trim();
        ActivityChange made = new(ActivityKind.CreatedThroughForm, To: form.Name, TargetId: form.Id);
        TaskItem task = await newTasks.AddAsync(new NewTask(form.ProjectId, name, made), cancellationToken);
        task.RequestedDate = filling.AnswerFor(FormAnswerPlace.RequestedDate)?.Date;
        task.Describe(TextLimit.OF_FORM_ANSWERS.Store(filling.ToDescription(), markdownText));
        db.FormMadeTasks.Add(new FormMadeTask { Task = task, FormId = form.Id });
        await changes.SaveSoFarAsync(cancellationToken);
        await hands.GiveNewAsync([new PlacedTask(task, new AssignmentPlacement(form.Project.TeamId))], cancellationToken);
        return task.Id;
    }
}

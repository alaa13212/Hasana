using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.ProjectEdits;

internal sealed class ProjectEditor(IProjectService projects, IStatusUpdateService updates, IOrganisationCalendar calendar, TimeProvider clock, IStringLocalizer<Strings> localizer) : IProjectEditor
{
    /// <summary>Sends <paramref name="edit" />; a refusal that needs no answer from the server waits until the edit was shown, so that taking it back shows too.</summary>
    public async Task SendAsync(ProjectEditBase edit)
    {
        try
        {
            await AskAsync(edit);
        }
        catch (RefusedException)
        {
            await Task.Yield();
            throw;
        }
    }

    private Task AskAsync(ProjectEditBase edit) => edit switch
    {
        ProjectEditBase.ToOwner named => projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = named.ProjectId, PersonId = named.Owner?.Id }, CancellationToken.None),
        ProjectEditBase.ToDates dates => projects.SetDatesAsync(new ProjectDatesForm { ProjectId = dates.ProjectId, Start = dates.Start, TargetFinish = dates.TargetFinish }, CancellationToken.None),
        ProjectEditBase.ToStatus said => PostAsync(said),
        _ => throw new ArgumentOutOfRangeException(nameof(edit)),
    };

    private async Task PostAsync(ProjectEditBase.ToStatus said)
    {
        WorkingCalendar? days = await calendar.ReadAsync(CancellationToken.None);
        DateOnly today = days?.Today ?? DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        await updates.PostAsync(new NewStatusUpdateForm { ProjectId = said.ProjectId, Value = said.Status, Title = localizer["ShortStatusUpdateTitle", localizer.ShortDate(today, days)], ShouldKeepDraft = true }, CancellationToken.None);
    }
}

using Hasana.Application.Goals;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.GoalEdits;

internal sealed class GoalEditor(IGoalService goals, IGoalStatusUpdateService updates, IOrganisationCalendar calendar, TimeProvider clock, IStringLocalizer<Strings> localizer) : IGoalEditor
{
    public Task SendAsync(GoalEditBase edit) => RefusalTiming.AskOnceShownAsync(() => AskAsync(edit));

    private Task AskAsync(GoalEditBase edit) => edit switch
    {
        GoalEditBase.ToName named => goals.RenameAsync(new GoalNameForm { GoalId = named.GoalId, Name = named.Name }, CancellationToken.None),
        GoalEditBase.ToOwner named => goals.SetOwnerAsync(new GoalOwnerForm { GoalId = named.GoalId, PersonId = named.Owner?.Id }, CancellationToken.None),
        GoalEditBase.ToPeriod moved => goals.SetPeriodAsync(new GoalPeriodForm { GoalId = moved.GoalId, Period = moved.Period }, CancellationToken.None),
        GoalEditBase.ToCadence owed => goals.SetCadenceAsync(new GoalCadenceForm { GoalId = owed.GoalId, Cadence = owed.Cadence }, CancellationToken.None),
        GoalEditBase.ToVisibility made => goals.SetVisibilityAsync(new GoalVisibilityForm { GoalId = made.GoalId, Visibility = made.Visibility }, CancellationToken.None),
        GoalEditBase.ToStatus said => PostAsync(said),
        _ => throw new ArgumentOutOfRangeException(nameof(edit)),
    };

    private async Task PostAsync(GoalEditBase.ToStatus said)
    {
        WorkingCalendar? days = await calendar.ReadAsync(CancellationToken.None);
        DateOnly today = days?.Today ?? DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        await updates.PostAsync(new NewGoalStatusUpdateForm { GoalId = said.GoalId, Value = said.Status, Title = localizer["ShortStatusUpdateTitle", localizer.ShortDate(today, days)] }, CancellationToken.None);
    }
}

using Hasana.Application.Goals;
using Hasana.Domain.Calendar;
using Hasana.Domain.Goals;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Undo;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.GoalEdits;

internal sealed class GoalEditor(IGoalService goals, IGoalStatusUpdateService updates, IGoalProgressService progress, IOrganisationCalendar calendar, IUndoOffers offers, TimeProvider clock, IStringLocalizer<Strings> localizer) : IGoalEditor
{
    public Task SendAsync(GoalEditBase edit) => RefusalTiming.AskOnceShownAsync(() => AskAsync(edit));

    private Task AskAsync(GoalEditBase edit) => edit switch
    {
        GoalEditBase.ToName named => goals.RenameAsync(new GoalNameForm { GoalId = named.GoalId, Name = named.Name }, CancellationToken.None),
        GoalEditBase.ToOwner named => goals.SetOwnerAsync(new GoalOwnerForm { GoalId = named.GoalId, PersonId = named.Owner?.Id }, CancellationToken.None),
        GoalEditBase.ToPeriod moved => goals.SetPeriodAsync(new GoalPeriodForm { GoalId = moved.GoalId, Period = moved.Period }, CancellationToken.None),
        GoalEditBase.ToCadence owed => goals.SetCadenceAsync(new GoalCadenceForm { GoalId = owed.GoalId, Cadence = owed.Cadence }, CancellationToken.None),
        GoalEditBase.ToVisibility made => goals.SetVisibilityAsync(new GoalVisibilityForm { GoalId = made.GoalId, Visibility = made.Visibility }, CancellationToken.None),
        GoalEditBase.ToStatus said => GoalStatusUpdate.IsOpen(said.Status) ? PostAsync(said) : CloseAsync(said),
        GoalEditBase.ToOpen opened => updates.ReopenAsync(opened.GoalId, CancellationToken.None),
        GoalEditBase.ToValue set => progress.SetValueAsync(new GoalValueForm { GoalId = set.GoalId, Line = set.Line, Number = set.Number }, CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(edit)),
    };

    /// <summary>Closes a goal with its result, offering at once to open it again.</summary>
    private Task CloseAsync(GoalEditBase.ToStatus ended)
    {
        Task closing = updates.CloseAsync(new GoalClosingForm { GoalId = ended.GoalId, Result = ended.Status }, CancellationToken.None);
        UndoOffer offer = UndoOffer.OfArrangement(localizer["GoalClosedAs", localizer.Name(ended.Status)], async () =>
        {
            await closing;
            await updates.ReopenAsync(ended.GoalId, CancellationToken.None);
        });
        return offers.OfferAsync(offer, AnswerAsync());

        async Task<UndoOffer?> AnswerAsync()
        {
            await closing;
            return offer;
        }
    }

    private async Task PostAsync(GoalEditBase.ToStatus said)
    {
        WorkingCalendar? days = await calendar.ReadAsync(CancellationToken.None);
        DateOnly today = days?.Today ?? DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        await updates.PostAsync(new NewGoalStatusUpdateForm { GoalId = said.GoalId, Value = said.Status, Title = localizer["ShortStatusUpdateTitle", localizer.ShortDate(today, days)] }, CancellationToken.None);
    }
}

using Hasana.Application.DailyRoutines;
using Hasana.Domain.DailyRoutines;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace Hasana.Server.Client.Navigation;

/// <summary><see cref="IDailyRoutineGuide" /> kept while the app is open.</summary>
internal sealed class DailyRoutineGuide : IDailyRoutineGuide, IDisposable
{
    public event EventHandler? Changed;

    private readonly NavigationManager _navigation;
    private readonly IOrganisationCalendar _calendar;
    private DailyRoutineView _routine = DailyRoutineView.NONE;

    /// <summary>The step whose link was pressed and whose page is not open yet.</summary>
    private DailyRoutineStep? _chosen;

    public DailyRoutineStep? Step { get; private set; }

    public bool IsStepDone => Step is { } step && (IsRoutineDone || _routine.Steps.Any(item => item.Step == step && item.IsDone));

    public bool IsRoutineDone => Step is not null && _routine.FinishedDay is not null;

    public DailyRoutineStep? Next => _routine.NextStep?.Step;

    public DailyRoutineGuide(NavigationManager navigation, IOrganisationCalendar calendar)
    {
        _navigation = navigation;
        _calendar = calendar;
        _navigation.LocationChanged += FollowPage;
        _calendar.DayChanged += EndDay;
    }

    public void Dispose()
    {
        _navigation.LocationChanged -= FollowPage;
        _calendar.DayChanged -= EndDay;
    }

    public void Choose(DailyRoutineStep step) => _chosen = step;

    public void Stay() => _chosen = null;

    public void Take(DailyRoutineView routine)
    {
        _routine = routine;
        if (routine.Phase == DailyRoutinePhase.None)
            Forget();

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void End()
    {
        Forget();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Takes the step chosen for the page that opened, and forgets the one of a page that was left.</summary>
    private void FollowPage(object? sender, LocationChangedEventArgs args)
    {
        DailyRoutineStep? step = _chosen ?? Step;
        _chosen = null;
        Step = step is { } opened && _navigation.IsOn(DailyRoutineLink.PathOf(opened)) ? opened : null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Forget()
    {
        Step = null;
        _chosen = null;
    }

    private void EndDay(object? sender, EventArgs args) => End();
}

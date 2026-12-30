using Hasana.Domain.DailyRoutines;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Extensions;

/// <summary>Where the steps of the Daily routine lead.</summary>
public static class DailyRoutineStepExtensions
{
    /// <summary>The address of the page where the work of <paramref name="step" /> is.</summary>
    public static string PageOf(this DailyRoutineStep step) => step switch
    {
        DailyRoutineStep.Inbox => InboxPage.ROUTE,
        DailyRoutineStep.LateTasks or DailyRoutineStep.Answers or DailyRoutineStep.PlannedWork => MyTasksPage.ROUTE,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "This step has no page."),
    };
}

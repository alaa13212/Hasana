using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Domain.DailyRoutines;

namespace Hasana.Application.DailyRoutines;

/// <summary>Where the work of the Daily routine's steps is.</summary>
public static class DailyRoutineLink
{
    /// <summary>The element id of the box on the Home page that takes Today's update.</summary>
    public const string TODAYS_UPDATE_ID = "todays-update";

    /// <summary>The path that shows that box in view.</summary>
    public const string TODAYS_UPDATE_PATH = $"/#{TODAYS_UPDATE_ID}";

    /// <summary>The path of the place where the work of <paramref name="step" /> is.</summary>
    public static string PathOf(DailyRoutineStep step) => step switch
    {
        DailyRoutineStep.Inbox => InboxLink.ROUTE,
        DailyRoutineStep.LateTasks or DailyRoutineStep.Answers or DailyRoutineStep.PlannedWork => MyTasksLink.PATH,
        DailyRoutineStep.TodaysUpdate => TODAYS_UPDATE_PATH,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "This step has no page."),
    };
}

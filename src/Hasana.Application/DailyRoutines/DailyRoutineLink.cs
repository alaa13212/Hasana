using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Domain.DailyRoutines;

namespace Hasana.Application.DailyRoutines;

/// <summary>Where the work of the Daily routine's steps is.</summary>
public static class DailyRoutineLink
{
    /// <summary>The path of the page where the work of <paramref name="step" /> is.</summary>
    public static string PathOf(DailyRoutineStep step) => step == DailyRoutineStep.Inbox ? InboxLink.ROUTE : MyTasksLink.PATH;
}

namespace Hasana.Server.Client.Browser;

/// <summary>What runs on each step of a drag on a Calendar view, and with how many months or weeks to turn, back when negative, while a task is held where that turns the page.</summary>
public sealed record CalendarGestures(Func<CalendarDrag, Task> OnDragged, Func<int, Task> OnTurned);

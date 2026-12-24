namespace Hasana.Server.Client.Browser;

/// <summary>
///     What the page does for the viewer's side in the browser: opens the attachment whose link was clicked, moves some files on, or back
///     when negative, hears of a file the browser could not show, by its id, leaves the dialog when the open file holds what is not saved, and
///     forgets the open file once the dialog is closed.
/// </summary>
public sealed record ViewerActions(Func<long, Task> Open, Func<int, Task> Move, Func<long, Task> Fail, Func<Task> Leave, Func<Task> Close);

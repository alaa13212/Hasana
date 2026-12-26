namespace Hasana.Application.Inbox;

/// <summary>The words of an Inbox group's row, and the name of the project, team or Public form they hold as <c>Subject</c>; null when they name none.</summary>
public readonly record struct InboxGroupWords(string Text, string? Subject);

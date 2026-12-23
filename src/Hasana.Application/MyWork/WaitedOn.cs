namespace Hasana.Application.MyWork;

/// <summary>A person, a team or a task that a task waits on, by its name; null for a task the reader may not read.</summary>
public sealed record WaitedOn(string? Name);

using Hasana.Application.Refusals;

namespace Hasana.Application.Selections;

/// <summary>A task that stops a change of its Selection, and why; <paramref name="Name" /> is null when the caller may not read it.</summary>
public sealed record BlockingTask(long TaskId, string? Name, Refusal Reason);

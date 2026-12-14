using Hasana.Application.People;
using Hasana.Domain.Activity;

namespace Hasana.Application.Activity;

/// <summary>One entry of a task's activity history, with who made the change, the person it assigned the task to, and any reason.</summary>
public sealed record ActivityView(PersonSummary Actor, DateTimeOffset At, ActivityKind Kind, string? From, string? To, PersonSummary? Target, string? Reason = null);

using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Activity;

/// <summary>A task's move to a status at a time.</summary>
internal readonly record struct StatusMove(WorkStatus Status, DateTimeOffset At);

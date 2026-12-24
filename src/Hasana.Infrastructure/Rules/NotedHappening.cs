using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Something a save does to a task, whose id is known once it is saved.</summary>
internal readonly record struct NotedHappening(Func<long> TaskId, TaskHappening Happening);

using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>The task whose Appreciations are read, and the id of the person reading them.</summary>
public readonly record struct AppreciationReading(TaskItem Task, long ReaderId);

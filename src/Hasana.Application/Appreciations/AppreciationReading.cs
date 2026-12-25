using Hasana.Domain.Tasks;

namespace Hasana.Application.Appreciations;

/// <summary>The task whose Appreciations are read, the id of the person reading them, and whether the Inbox item that tells them of these is New.</summary>
public readonly record struct AppreciationReading(TaskItem Task, long ReaderId, bool IsItemNew);

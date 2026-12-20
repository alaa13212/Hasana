namespace Hasana.Domain.Tasks;

/// <summary>A person about to change a task, and whether they may change it.</summary>
public readonly record struct TaskChanger(long PersonId, bool CanChangeTask);

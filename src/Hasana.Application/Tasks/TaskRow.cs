using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A task as a list shows it: its name, status and how many subtasks it has.</summary>
public sealed record TaskRow(long Id, string Name, WorkStatus Status, int SubtaskCount);

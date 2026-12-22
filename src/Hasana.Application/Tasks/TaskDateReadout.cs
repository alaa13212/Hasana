using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>Who reads a task's dates: the person, and what they may do in the task's team.</summary>
public readonly record struct TaskDateReadout(TaskChanger Reader, TeamRights TeamRights);

using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>Who reads a task's dates: the person, what they may do in the task's team, and the id of the project they read it in.</summary>
public readonly record struct TaskDateReadout(TaskChanger Reader, TeamRights TeamRights, long ProjectId);

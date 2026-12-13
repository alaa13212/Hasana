using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A task with the reviews it has.</summary>
internal readonly record struct ReviewedTask(TaskItem Task, TaskReviewState Reviews);

using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Activity;

/// <summary>A task's description changing from <paramref name="Before" /> to <paramref name="After" />.</summary>
internal readonly record struct DescriptionEdit(TaskItem Task, string Before, string After);

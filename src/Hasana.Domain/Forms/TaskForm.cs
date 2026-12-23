using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A <see cref="Form" /> that made a task.</summary>
[PrimaryKey(nameof(TaskId), nameof(FormId))]
[Index(nameof(FormId))]
public sealed class TaskForm : ITaskScoped
{
    public long TaskId { get; set; }

    public long FormId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Form Form { get; set; } = null!;
}

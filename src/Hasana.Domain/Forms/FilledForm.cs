using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A <see cref="Form" /> that made a task or was filled in on it later, once however often it was.</summary>
[PrimaryKey(nameof(TaskId), nameof(FormId))]
[Index(nameof(FormId))]
public sealed class FilledForm : ITaskScoped
{
    public long TaskId { get; set; }

    public long FormId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Form Form { get; set; } = null!;
}

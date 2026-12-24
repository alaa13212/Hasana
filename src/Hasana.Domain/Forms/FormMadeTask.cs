using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>A task made through a <see cref="Form" />.</summary>
[PrimaryKey(nameof(TaskId), nameof(FormId))]
[Index(nameof(FormId))]
public sealed class FormMadeTask : ITaskScoped
{
    public long TaskId { get; set; }

    public long FormId { get; set; }

    public TaskItem Task { get; set; } = null!;

    public Form Form { get; set; } = null!;
}

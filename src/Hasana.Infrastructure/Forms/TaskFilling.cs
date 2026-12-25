using Hasana.Application.Forms;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Forms;

/// <summary>A Form, read with its project and questions, filled in on a task there is.</summary>
internal readonly record struct TaskFilling(TaskItem Task, Form Form, FormFilling Filling);

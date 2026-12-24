using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>One part of the name a <see cref="Form" /> gives its tasks while it is built from answers.</summary>
[Index(nameof(FormId))]
public sealed class FormNamePart : IWorkRecord, IPositioned
{
    public long Id { get; set; }

    public long FormId { get; set; }

    public FormNamePartKind Kind { get; set; }

    /// <summary>The id of the question whose answer the part is; null for the other kinds.</summary>
    public long? QuestionId { get; set; }

    /// <summary>Where the part stands in the name, counting from 1.</summary>
    public int Position { get; set; }

    public Form Form { get; set; } = null!;

    public FormQuestion? Question { get; set; }
}

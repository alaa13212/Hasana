using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>An option of an earlier question that shows a dependent question or heading when it is picked; any one of a question's conditions is enough.</summary>
[PrimaryKey(nameof(QuestionId), nameof(OptionId))]
[Index(nameof(OptionId))]
public sealed class FormCondition : IWorkRecord
{
    /// <summary>The question or heading that depends on the option.</summary>
    public long QuestionId { get; set; }

    public long OptionId { get; set; }

    public FormQuestion Question { get; set; } = null!;

    public FormOption Option { get; set; } = null!;
}

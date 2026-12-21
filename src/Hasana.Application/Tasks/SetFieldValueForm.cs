namespace Hasana.Application.Tasks;

/// <summary>What setting a task's custom field asks.</summary>
public sealed class SetFieldValueForm : FieldAnswerFormBase
{
    public long TaskId { get; set; }
}

using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A custom field value an agent sets on a task: as on a portfolio, or a date, or a duration such as "1h 30m"; none of them clears it.</summary>
public sealed record AgentTaskFieldChange(long FieldId, string? Text = null, decimal? Number = null, string? Option = null, DateOnly? Date = null, string? Duration = null)
    : AgentFieldChange(FieldId, Text, Number, Option)
{
    /// <summary>As in <see cref="AgentFieldChange" />; refuses a duration that cannot be read too.</summary>
    public override TForm AnswerFor<TForm>(IFieldSummary field)
    {
        TForm form = base.AnswerFor<TForm>(field);
        form.Date = Date;
        form.Seconds = string.IsNullOrWhiteSpace(Duration) ? null : Domain.Tasks.Duration.Read(Duration) ?? throw new RefusedException(Refusal.InvalidFieldValue);
        return form;
    }
}

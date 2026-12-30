using Hasana.Application.Refusals;
using Hasana.Application.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A field value an agent sets: text, a number, or a Dropdown's option by name; none of them clears it.</summary>
public record AgentFieldChange(long FieldId, string? Text = null, decimal? Number = null, string? Option = null)
{
    /// <summary>The answer the agent gives for <paramref name="field" />; refuses with <see cref="Refusal.InvalidFieldValue" /> when the field has no option of the name.</summary>
    public virtual TForm AnswerFor<TForm>(IFieldSummary field) where TForm : FieldAnswerFormBase, new()
    {
        CustomFieldOptionSummary? option = Option is null
            ? null
            : field.Options.FirstOrDefault(candidate => string.Equals(candidate.Name, Option, StringComparison.CurrentCultureIgnoreCase)) ?? throw new RefusedException(Refusal.InvalidFieldValue);
        return new TForm { FieldId = field.Id, Text = Text ?? string.Empty, Number = Number, OptionId = option?.Id };
    }
}

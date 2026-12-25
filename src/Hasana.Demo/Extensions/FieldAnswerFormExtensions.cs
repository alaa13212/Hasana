using System.Text.Json;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Demo.Extensions;

internal static class FieldAnswerFormExtensions
{
    /// <summary>Answers <paramref name="field" /> with <paramref name="value" />: a text, a number or the name of an option.</summary>
    public static void Answer(this FieldAnswerFormBase form, IFieldSummary field, JsonElement value)
    {
        form.FieldId = field.Id;
        switch (field.Kind)
        {
            case CustomFieldKind.Number:
                form.Number = value.GetDecimal();
                return;
            case CustomFieldKind.Dropdown:
                form.OptionId = field.Options.FirstOrDefault(option => option.Name == value.GetString())?.Id
                                ?? throw new InvalidOperationException($"The field {field.Name} has no option {value}.");
                return;
            default:
                form.Text = value.GetString()!;
                return;
        }
    }
}

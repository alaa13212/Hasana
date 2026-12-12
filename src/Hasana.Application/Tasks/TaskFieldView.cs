using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A custom field and a task's value for it; the answer of the field's kind is null while the task has no value.</summary>
/// <param name="ProjectName">The project the field is from, when the caller reads the task in more than one; null otherwise.</param>
public sealed record TaskFieldView(long FieldId, string Name, CustomFieldKind Kind, IReadOnlyList<CustomFieldOptionSummary> Options, string? Text, decimal? Number, long? OptionId, string? ProjectName = null);

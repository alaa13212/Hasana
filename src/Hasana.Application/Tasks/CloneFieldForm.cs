using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What copying a custom field asks: the field and the project that gets the copy.</summary>
public sealed class CloneFieldForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the field to copy; null until one is picked.</summary>
    [Chosen(Refusal.MissingField, Refusal.UnknownField)]
    public long? FieldId { get; set; }
}

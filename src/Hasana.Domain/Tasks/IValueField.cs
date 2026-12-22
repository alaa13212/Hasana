using Hasana.Domain.Positions;

namespace Hasana.Domain.Tasks;

/// <summary>A named value of one kind that items may carry: a project's custom field on its tasks, or a Portfolio field on what its portfolio lists.</summary>
public interface IValueField<TOption> : INamed, IPositioned where TOption : IFieldOption
{
    new string Name { get; set; }

    CustomFieldKind Kind { get; set; }

    /// <summary>The options of a Dropdown field, in the order they are offered; empty for the other kinds.</summary>
    List<TOption> Options { get; }
}

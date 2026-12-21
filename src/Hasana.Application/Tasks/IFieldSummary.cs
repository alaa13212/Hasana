using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A field as its owner lists it, a project's custom field or a Portfolio field.</summary>
public interface IFieldSummary : INamed
{
    CustomFieldKind Kind { get; }

    /// <summary>The options of a Dropdown in the order they are offered; empty for the other kinds.</summary>
    IReadOnlyList<CustomFieldOptionSummary> Options { get; }
}

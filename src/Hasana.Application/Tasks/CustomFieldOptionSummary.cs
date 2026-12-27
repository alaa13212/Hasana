using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>One choice of a Dropdown field, a custom field or a Portfolio field.</summary>
public sealed record CustomFieldOptionSummary(long Id, string Name) : INamed
{
    /// <summary>The options as <paramref name="answers" /> have them, before the server answers.</summary>
    public static IReadOnlyList<CustomFieldOptionSummary> Unsaved(IEnumerable<FieldOptionAnswer> answers) => answers.Select((answer, index) => new CustomFieldOptionSummary(answer.Id ?? -index - 1, answer.Name)).ToList();

    /// <summary>The summary of <paramref name="option" />.</summary>
    public static CustomFieldOptionSummary From(IFieldOption option) => new(option.Id, option.Name);

    /// <summary>The options of a field that is not saved yet, with these names in order, each known by its place from 1.</summary>
    public static IReadOnlyList<CustomFieldOptionSummary> Unsaved(IEnumerable<string> names) => names.Select((name, index) => new CustomFieldOptionSummary(index + 1, name)).ToList();
}

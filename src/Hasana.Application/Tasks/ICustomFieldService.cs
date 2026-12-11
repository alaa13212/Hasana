using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ICustomFieldService
{
    /// <summary>Every custom field of the workspace, in the order they were created.</summary>
    Task<IReadOnlyList<CustomFieldSummary>> GetCustomFieldsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Creates a custom field and answers its id. Whoever works on any team's projects may; anyone else is refused with
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />.
    /// </summary>
    Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a task's value for a custom field, or clears it when the form has none, under the rule of editing the task;
    ///     refuses with <see cref="Refusal.UnknownField" /> or <see cref="Refusal.InvalidFieldValue" />.
    /// </summary>
    Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken);
}

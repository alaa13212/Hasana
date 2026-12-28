using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

/// <summary>
///     The custom fields of projects. Changing a project's fields asks that the caller may change the project, else refuses with
///     <see cref="Refusal.ProjectChangeNotAllowed" />; a field of a project the caller may not read is <see cref="Refusal.UnknownField" />.
/// </summary>
[RemoteService]
public interface ICustomFieldService
{
    /// <summary>A project's fields: those on its list in their order, then those off it by name; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<CustomFieldSummary>> GetProjectFieldsAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>The fields on the lists of every other project the caller may read, for copying into the project.</summary>
    Task<IReadOnlyList<CloneableField>> GetCloneableFieldsAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Creates a field at the end of a project's list and answers its id; refuses with <see cref="Refusal.TooManyCustomFields" /> and with
    ///     <see cref="Refusal.TooManyFieldOptions" />.
    /// </summary>
    Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Copies a listed field's name, kind and options to the end of another project's list, without any task's value, and answers the copy's id; refuses with
    ///     <see cref="Refusal.TooManyCustomFields" />, and keeps every option of a Dropdown.
    /// </summary>
    Task<long> CloneCustomFieldAsync(CloneFieldForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Renames a field and renames, reorders and adds to a Dropdown's options; refuses with <see cref="Refusal.FieldOptionRemoved" /> and, when it adds
    ///     options past the limit, with <see cref="Refusal.TooManyFieldOptions" />.
    /// </summary>
    Task EditCustomFieldAsync(EditCustomFieldForm form, CancellationToken cancellationToken);

    /// <summary>Moves a field up or down its project's list.</summary>
    Task MoveCustomFieldAsync(MoveCustomFieldForm form, CancellationToken cancellationToken);

    /// <summary>Takes a field off its project's list, or puts it back at the end; tasks keep their values.</summary>
    Task SetFieldListingAsync(FieldListingForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets a task's value for a custom field, or clears it when the form has none, under the rule of editing the task;
    ///     refuses with <see cref="Refusal.UnknownField" />, <see cref="Refusal.FieldNotOnTask" /> or <see cref="Refusal.InvalidFieldValue" />.
    /// </summary>
    Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken);
}

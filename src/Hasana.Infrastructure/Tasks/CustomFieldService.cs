using System.Globalization;
using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class CustomFieldService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IVisibility visibility, IActivityLog activity, ISharedReads reads) : ICustomFieldService
{
    public async Task<IReadOnlyList<CustomFieldSummary>> GetProjectFieldsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => field.ProjectId == projectId)
            .ToListAsync(cancellationToken);
        IEnumerable<CustomField> listed = fields.Where(field => !field.IsOffList).OrderBy(field => field.Position).ThenBy(field => field.Id);
        IEnumerable<CustomField> unlisted = fields.Where(field => field.IsOffList).OrderBy(field => field.Name, StringComparer.OrdinalIgnoreCase).ThenBy(field => field.Id);
        return listed.Concat(unlisted)
            .Select(CustomFieldSummary.From)
            .ToList();
    }

    public async Task<IReadOnlyList<CloneableField>> GetCloneableFieldsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
        return await (await ReadableListedAsync(cancellationToken))
            .Where(field => field.ProjectId != projectId)
            .OrderBy(field => field.Project.Name).ThenBy(field => field.ProjectId).ThenBy(field => field.Position).ThenBy(field => field.Id)
            .Select(CloneableField.FROM_FIELD)
            .ToListAsync(cancellationToken);
    }

    public async Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        CustomField? field = null;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            field = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), Kind = form.Kind };
            field.OfferOptions(form.OptionNames);
            await AddToListAsync(field, cancellationToken);
        }, cancellationToken);
        return field!.Id;
    }

    public async Task<long> CloneCustomFieldAsync(CloneFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        CustomField? copy = null;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            CustomField source = await (await ReadableListedAsync(cancellationToken)).WithOptions<CustomField, CustomFieldOption>().AsNoTracking()
                                     .SingleOrDefaultAsync(field => field.Id == form.FieldId, cancellationToken)
                                 ?? throw new RefusedException(Refusal.UnknownField);
            copy = new() { ProjectId = form.ProjectId, Name = source.Name, Kind = source.Kind };
            copy.Options.AddRange(source.Options.Select(option => new CustomFieldOption { Name = option.Name, Position = option.Position }));
            await AddToListAsync(copy, cancellationToken);
        }, cancellationToken);
        return copy!.Id;
    }

    public async Task EditCustomFieldAsync(EditCustomFieldForm form, CancellationToken cancellationToken) =>
        await ChangeFieldAsync(form.FieldId, async field =>
        {
            RefusalRules.Enforce(form);
            await FieldsOf(field.ProjectId).RequireFreeNameAsync(field, form.Name.Trim(), cancellationToken);
            field.Edit(form);
            await CarryToFormsAsync(field, cancellationToken);
        }, cancellationToken);

    public async Task MoveCustomFieldAsync(MoveCustomFieldForm form, CancellationToken cancellationToken) =>
        await ChangeFieldAsync(form.FieldId, async field =>
        {
            if (field.IsOffList)
                return;

            List<CustomField> listed = await FieldsOf(field.ProjectId).Where(item => !item.IsOffList)
                .OrderBy(item => item.Position).ThenBy(item => item.Id).ToListAsync(cancellationToken);
            listed.Move(field, form.Places);
        }, cancellationToken);

    public async Task SetFieldListingAsync(FieldListingForm form, CancellationToken cancellationToken) =>
        await ChangeFieldAsync(form.FieldId, async field =>
        {
            if (field.IsOffList != form.IsListed)
                return;

            if (form.IsListed)
                field.Position = await EndOfListAsync(field.ProjectId, cancellationToken);

            field.IsOffList = !form.IsListed;
        }, cancellationToken);

    public async Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            CustomField field = await reads.OnceAsync(form.FieldId, () => FindReadableAsync(form.FieldId, cancellationToken));
            if (field.IsOffList || !await db.HomesOf(task.Id).AnyAsync(home => home.ProjectId == field.ProjectId, cancellationToken))
                throw new RefusedException(Refusal.FieldNotOnTask);

            FieldAnswer answer = field.Accept(form);
            TaskFieldValue? existing = await db.TaskFieldValues.SingleOrDefaultAsync(item => item.TaskId == task.Id && item.CustomFieldId == field.Id, cancellationToken);
            if (existing is not null)
                db.TaskFieldValues.Remove(existing);

            if (!answer.IsEmpty)
            {
                TaskFieldValue given = TaskFieldValue.From(field.Id, answer);
                given.TaskId = task.Id;
                db.TaskFieldValues.Add(given);
            }

            if (ChangeOf(new FieldEdit(field, existing, answer)) is { } change)
                activity.Record(task, change);
        }, cancellationToken);
    }

    /// <summary>The activity <paramref name="edit" /> makes, or null when the value reads the same after it.</summary>
    private static ActivityChange? ChangeOf(FieldEdit edit)
    {
        string? before = edit.Before?.ReadAs(edit.Field.Options, CultureInfo.InvariantCulture);
        string? after = edit.After.ReadAs(edit.Field.Options, CultureInfo.InvariantCulture);
        if (before == after)
            return null;

        return after is null
            ? new ActivityChange(ActivityKind.FieldCleared, From: edit.Field.Name, TargetId: edit.Field.Id)
            : new ActivityChange(ActivityKind.FieldSet, From: edit.Field.Name, To: after.CutTo(TaskActivity.MAX_VALUE_LENGTH), TargetId: edit.Field.Id);
    }

    private IQueryable<CustomField> FieldsOf(long projectId) => db.CustomFields.Where(field => field.ProjectId == projectId);

    /// <summary>Has the single choices of Forms linked to a Dropdown, read with its options, offer what it offers now, as a new version of each Form.</summary>
    private async Task CarryToFormsAsync(CustomField field, CancellationToken cancellationToken)
    {
        List<FormQuestion> linked = await db.FormQuestions.Include(question => question.Options).Include(question => question.Form)
            .Where(question => question.CustomFieldId == field.Id && question.Kind == FormQuestionKind.SingleChoice)
            .ToListAsync(cancellationToken);
        foreach (Form form in linked.Where(question => question.FollowOptions(field)).Select(question => question.Form).ToHashSet())
            form.Version++;
    }

    /// <summary>Adds a new field at the end of its project's list.</summary>
    private async Task AddToListAsync(CustomField field, CancellationToken cancellationToken)
    {
        await FieldsOf(field.ProjectId).RequireFreeNameAsync(field, field.Name, cancellationToken);
        field.Position = await EndOfListAsync(field.ProjectId, cancellationToken);
        db.CustomFields.Add(field);
    }

    private async Task<int> EndOfListAsync(long projectId, CancellationToken cancellationToken) =>
        (await FieldsOf(projectId).Where(field => !field.IsOffList).MaxAsync(field => (int?)field.Position, cancellationToken) ?? 0) + 1;

    /// <summary>Changes a field of a project the caller works on; refuses as <see cref="FindReadableAsync" /> does.</summary>
    private async Task ChangeFieldAsync(long fieldId, Func<CustomField, Task> decide, CancellationToken cancellationToken)
    {
        long projectId = (await FindReadableAsync(fieldId, cancellationToken)).ProjectId;
        await changes.ChangeProjectAsync(projectId, async () => await decide(await FindReadableAsync(fieldId, cancellationToken)), cancellationToken);
    }

    /// <summary>The field with <paramref name="fieldId" /> and its options, tracked; refuses with <see cref="Refusal.UnknownField" /> unless the caller may read its project.</summary>
    private async Task<CustomField> FindReadableAsync(long fieldId, CancellationToken cancellationToken) =>
        await (await ReadableAsync(cancellationToken)).WithOptions<CustomField, CustomFieldOption>().SingleOrDefaultAsync(field => field.Id == fieldId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownField);

    /// <summary>The fields of the projects the caller may read.</summary>
    private async Task<IQueryable<CustomField>> ReadableAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return db.CustomFields.Where(field => readable.Contains(field.ProjectId));
    }

    /// <summary>The fields on the lists of the projects the caller may read.</summary>
    private async Task<IQueryable<CustomField>> ReadableListedAsync(CancellationToken cancellationToken) =>
        (await ReadableAsync(cancellationToken)).Where(field => !field.IsOffList);

    /// <summary>A change of a field's value on one task, from the value it had, if any, to the one it gets.</summary>
    private sealed record FieldEdit(CustomField Field, TaskFieldValue? Before, FieldAnswer After);
}

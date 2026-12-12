using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class CustomFieldService(HasanaDbContext db, ITaskAccess tasks, IProjectAccess access, IVisibility visibility, IActivityLog activity) : ICustomFieldService
{
    public async Task<IReadOnlyList<CustomFieldSummary>> GetProjectFieldsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        List<CustomField> fields = await WithOptions(db.CustomFields.AsNoTracking())
            .Where(field => field.ProjectId == projectId)
            .ToListAsync(cancellationToken);
        IEnumerable<CustomField> listed = fields.Where(field => !field.IsOffList).OrderBy(field => field.Position).ThenBy(field => field.Id);
        IEnumerable<CustomField> unlisted = fields.Where(field => field.IsOffList).OrderBy(field => field.Name, StringComparer.OrdinalIgnoreCase).ThenBy(field => field.Id);
        return listed.Concat(unlisted)
            .Select(field => new CustomFieldSummary(field.Id, field.Name, field.Kind, field.Options.Select(option => new CustomFieldOptionSummary(option.Id, option.Name)).ToList(), !field.IsOffList))
            .ToList();
    }

    public async Task<IReadOnlyList<CloneableField>> GetCloneableFieldsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireWorkOnProjectAsync(projectId, cancellationToken);
        return await (await ReadableListedAsync(cancellationToken))
            .Where(field => field.ProjectId != projectId)
            .OrderBy(field => field.Project.Name).ThenBy(field => field.ProjectId).ThenBy(field => field.Position).ThenBy(field => field.Id)
            .Select(field => new CloneableField(field.Id, field.Name, field.Kind, field.Project.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        if ((form.Kind == CustomFieldKind.Dropdown) != (form.OptionNames.Count > 0))
            throw new RefusedException(Refusal.InvalidFieldOptions);

        CustomField field = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), Kind = form.Kind };
        for (int index = 0; index < form.OptionNames.Count; index++)
            field.Options.Add(new CustomFieldOption { Name = form.OptionNames[index].Trim(), Position = index + 1 });

        return await AddToListAsync(field, cancellationToken);
    }

    public async Task<long> CloneCustomFieldAsync(CloneFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        CustomField source = await WithOptions(await ReadableListedAsync(cancellationToken)).AsNoTracking()
                                 .SingleOrDefaultAsync(field => field.Id == form.FieldId, cancellationToken)
                             ?? throw new RefusedException(Refusal.UnknownField);
        CustomField copy = new() { ProjectId = form.ProjectId, Name = source.Name, Kind = source.Kind };
        copy.Options.AddRange(source.Options.Select(option => new CustomFieldOption { Name = option.Name, Position = option.Position }));
        return await AddToListAsync(copy, cancellationToken);
    }

    public async Task EditCustomFieldAsync(EditCustomFieldForm form, CancellationToken cancellationToken)
    {
        CustomField field = await FindForChangeAsync(form.FieldId, cancellationToken);
        RefusalRules.Enforce(form);
        if ((field.Kind == CustomFieldKind.Dropdown) != (form.Options.Count > 0))
            throw new RefusedException(Refusal.InvalidFieldOptions);

        List<long> keptIds = form.Options.Where(answer => answer.Id is not null).Select(answer => answer.Id!.Value).ToList();
        if (keptIds.Count != field.Options.Count || field.Options.Any(option => !keptIds.Contains(option.Id)))
            throw new RefusedException(Refusal.FieldOptionRemoved);

        string name = form.Name.Trim();
        if (name != field.Name)
        {
            await RequireFreeNameAsync(field, name, cancellationToken);
            field.Name = name;
        }

        for (int index = 0; index < form.Options.Count; index++)
        {
            FieldOptionAnswer answer = form.Options[index];
            CustomFieldOption? option = field.Options.SingleOrDefault(item => item.Id != 0 && item.Id == answer.Id);
            if (option is null)
                field.Options.Add(option = new CustomFieldOption { CustomField = field });

            option.Name = answer.Name.Trim();
            option.Position = index + 1;
        }

        await SaveNamedAsync(cancellationToken);
    }

    public async Task MoveCustomFieldAsync(MoveCustomFieldForm form, CancellationToken cancellationToken)
    {
        CustomField field = await FindForChangeAsync(form.FieldId, cancellationToken);
        if (field.IsOffList)
            return;

        List<CustomField> listed = await db.CustomFields.Where(item => item.ProjectId == field.ProjectId && !item.IsOffList)
            .OrderBy(item => item.Position).ThenBy(item => item.Id).ToListAsync(cancellationToken);
        int from = listed.FindIndex(item => item.Id == field.Id);
        int to = (int)Math.Clamp((long)from + form.Places, 0, listed.Count - 1);
        listed.RemoveAt(from);
        listed.Insert(to, field);
        for (int index = 0; index < listed.Count; index++)
            listed[index].Position = index + 1;

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetFieldListingAsync(FieldListingForm form, CancellationToken cancellationToken)
    {
        CustomField field = await FindForChangeAsync(form.FieldId, cancellationToken);
        if (field.IsOffList != form.IsListed)
            return;

        if (form.IsListed)
            field.Position = await EndOfListAsync(field.ProjectId, cancellationToken);

        field.IsOffList = !form.IsListed;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        CustomField field = await FindReadableAsync(form.FieldId, cancellationToken);
        long topLevelId = await db.ReadTopLevelTaskIdAsync(task, cancellationToken);
        if (field.IsOffList || !await db.TaskHomes.AnyAsync(home => home.TaskId == topLevelId && home.ProjectId == field.ProjectId, cancellationToken))
            throw new RefusedException(Refusal.FieldNotOnTask);

        TaskFieldValue value = ValueOf(field, form);
        TaskFieldValue? existing = await db.TaskFieldValues.SingleOrDefaultAsync(item => item.TaskId == task.Id && item.CustomFieldId == field.Id, cancellationToken);
        if (existing is not null)
            db.TaskFieldValues.Remove(existing);

        if (value.Text is not null || value.Number is not null || value.OptionId is not null)
        {
            value.TaskId = task.Id;
            value.CustomFieldId = field.Id;
            db.TaskFieldValues.Add(value);
        }

        if (ChangeOf(new FieldEdit(field, existing, value)) is { } change)
            activity.Record(task, change);

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>What <paramref name="value" /> reads as for <paramref name="field" />: its text, its number or its option's name; null when it holds none.</summary>
    private static string? DescriptionOf(CustomField field, TaskFieldValue? value) =>
        value?.Text ?? value?.Number?.ToInvariantString() ?? field.Options.SingleOrDefault(option => option.Id == value?.OptionId)?.Name;

    /// <summary>The activity <paramref name="edit" /> makes, or null when the value reads the same after it.</summary>
    private static ActivityChange? ChangeOf(FieldEdit edit)
    {
        string? before = DescriptionOf(edit.Field, edit.Before);
        string? after = DescriptionOf(edit.Field, edit.After);
        if (before == after)
            return null;

        return after is null
            ? new ActivityChange(ActivityKind.FieldCleared, From: edit.Field.Name, TargetId: edit.Field.Id)
            : new ActivityChange(ActivityKind.FieldSet, From: edit.Field.Name, To: after.CutTo(TaskActivity.MAX_VALUE_LENGTH), TargetId: edit.Field.Id);
    }

    /// <summary>The value the form gives for <paramref name="field" />; refuses with <see cref="Refusal.InvalidFieldValue" /> when it answers for another kind.</summary>
    private static TaskFieldValue ValueOf(CustomField field, SetFieldValueForm form)
    {
        string? text = string.IsNullOrWhiteSpace(form.Text) ? null : form.Text.Trim();
        bool isForeign = field.Kind switch
        {
            CustomFieldKind.Text => form.Number is not null || form.OptionId is not null,
            CustomFieldKind.Number => text is not null || form.OptionId is not null,
            _ => text is not null || form.Number is not null || form.OptionId is { } id && field.Options.All(option => option.Id != id),
        };
        return isForeign ? throw new RefusedException(Refusal.InvalidFieldValue) : new TaskFieldValue { Text = text, Number = form.Number, OptionId = form.OptionId };
    }

    private static IQueryable<CustomField> WithOptions(IQueryable<CustomField> fields) =>
        fields.Include(field => field.Options.OrderBy(option => option.Position).ThenBy(option => option.Id));

    /// <summary>Saves a new field at the end of its project's list and answers its id.</summary>
    private async Task<long> AddToListAsync(CustomField field, CancellationToken cancellationToken)
    {
        await RequireFreeNameAsync(field, field.Name, cancellationToken);
        field.Position = await EndOfListAsync(field.ProjectId, cancellationToken);
        db.CustomFields.Add(field);
        await SaveNamedAsync(cancellationToken);
        return field.Id;
    }

    private async Task<int> EndOfListAsync(long projectId, CancellationToken cancellationToken) =>
        (await db.CustomFields.Where(field => field.ProjectId == projectId && !field.IsOffList).MaxAsync(field => (int?)field.Position, cancellationToken) ?? 0) + 1;

    /// <summary>As <see cref="FindReadableAsync" />, then refuses unless the caller may change the field's project.</summary>
    private async Task<CustomField> FindForChangeAsync(long fieldId, CancellationToken cancellationToken)
    {
        CustomField field = await FindReadableAsync(fieldId, cancellationToken);
        await access.RequireWorkOnProjectAsync(field.ProjectId, cancellationToken);
        return field;
    }

    /// <summary>The field with <paramref name="fieldId" /> and its options, tracked; refuses with <see cref="Refusal.UnknownField" /> unless the caller may read its project.</summary>
    private async Task<CustomField> FindReadableAsync(long fieldId, CancellationToken cancellationToken) =>
        await WithOptions(await ReadableAsync(cancellationToken)).SingleOrDefaultAsync(field => field.Id == fieldId, cancellationToken)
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

    /// <summary>Refuses with <see cref="Refusal.DuplicateFieldName" /> when another field of <paramref name="field" />'s project is named <paramref name="name" />.</summary>
    private async Task RequireFreeNameAsync(CustomField field, string name, CancellationToken cancellationToken)
    {
        if (await db.CustomFields.Where(other => other.ProjectId == field.ProjectId && other.Id != field.Id).WhereNameIs(other => other.Name, name).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.DuplicateFieldName);
    }

    /// <summary>Saves a change to field names, refusing with <see cref="Refusal.DuplicateFieldName" /> when another request took the name first.</summary>
    private async Task SaveNamedAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsDuplicate())
        {
            throw new RefusedException(Refusal.DuplicateFieldName);
        }
    }

    /// <summary>A change of a field's value on one task, from the value it had, if any, to the one it gets.</summary>
    private sealed record FieldEdit(CustomField Field, TaskFieldValue? Before, TaskFieldValue After);
}

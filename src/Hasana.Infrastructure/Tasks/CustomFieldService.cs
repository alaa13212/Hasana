using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class CustomFieldService(HasanaDbContext db, ITaskAccess tasks, IProjectAccess access) : ICustomFieldService
{
    public async Task<IReadOnlyList<CustomFieldSummary>> GetCustomFieldsAsync(CancellationToken cancellationToken)
    {
        List<CustomField> fields = await db.CustomFields.AsNoTracking()
            .Include(field => field.Options.OrderBy(option => option.Position).ThenBy(option => option.Id))
            .OrderBy(field => field.Id)
            .ToListAsync(cancellationToken);
        return fields.Select(field => new CustomFieldSummary(field.Id, field.Name, field.Kind, field.Options.Select(option => new CustomFieldOptionSummary(option.Id, option.Name)).ToList())).ToList();
    }

    public async Task<long> CreateCustomFieldAsync(NewCustomFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnAnyAsync(cancellationToken);
        if ((form.Kind == CustomFieldKind.Dropdown) != (form.OptionNames.Count > 0))
            throw new RefusedException(Refusal.InvalidFieldOptions);

        string name = form.Name.Trim();
        if (await db.CustomFields.WhereNameIs(field => field.Name, name).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.DuplicateFieldName);

        CustomField field = new() { Name = name, Kind = form.Kind };
        for (int index = 0; index < form.OptionNames.Count; index++)
            field.Options.Add(new CustomFieldOption { Name = form.OptionNames[index].Trim(), Position = index + 1 });

        db.CustomFields.Add(field);
        await db.SaveChangesAsync(cancellationToken);
        return field.Id;
    }

    public async Task SetFieldValueAsync(SetFieldValueForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        CustomField field = await db.CustomFields.Include(item => item.Options).SingleOrDefaultAsync(item => item.Id == form.FieldId, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownField);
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

        await db.SaveChangesAsync(cancellationToken);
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
}

using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class FieldExtensions
{
    /// <summary>Gives a new field the options named <paramref name="names" />, as <see cref="CopyOptions{TOption}" /> does; refuses with <see cref="Refusal.TooManyFieldOptions" /> too.</summary>
    public static void OfferOptions<TOption>(this IValueField<TOption> field, IReadOnlyList<string> names) where TOption : IFieldOption, new()
    {
        ListLimit.OF_FIELD_OPTIONS.RequireRoom(0, names.Count);
        field.CopyOptions(names);
    }

    /// <summary>
    ///     Gives a new field the options of another, named <paramref name="names" />, in that order and however many; refuses with
    ///     <see cref="Refusal.MissingFieldOptions" /> when a Dropdown gets none and with <see cref="Refusal.FieldOptionsOutsideDropdown" /> when another kind gets some.
    /// </summary>
    public static void CopyOptions<TOption>(this IValueField<TOption> field, IReadOnlyList<string> names) where TOption : IFieldOption, new()
    {
        field.Kind.RequireOptionsFit(names.Count);
        for (int index = 0; index < names.Count; index++)
            field.Options.Add(new TOption { Name = names[index].Trim(), Position = index + 1 });
    }

    /// <summary>
    ///     Renames the field, whose options are loaded, and renames, reorders and adds to its options as <paramref name="form" /> gives them; refuses with
    ///     <see cref="Refusal.MissingFieldOptions" /> and <see cref="Refusal.FieldOptionsOutsideDropdown" /> as <see cref="CopyOptions{TOption}" /> does, with <see cref="Refusal.FieldOptionRemoved" /> when one it has is missing, and with <see cref="Refusal.TooManyFieldOptions" /> when it adds options past the limit.
    /// </summary>
    public static void Edit<TOption>(this IValueField<TOption> field, EditFieldFormBase form) where TOption : class, IFieldOption, new()
    {
        field.Kind.RequireOptionsFit(form.Options.Count);
        List<long> keptIds = form.Options.Where(answer => answer.Id is not null).Select(answer => answer.Id!.Value).ToList();
        if (keptIds.Count != field.Options.Count || field.Options.Any(option => !keptIds.Contains(option.Id)))
            throw new RefusedException(Refusal.FieldOptionRemoved);

        ListLimit.OF_FIELD_OPTIONS.RequireRoom(field.Options.Count, form.Options.Count);

        field.Name = form.Name.Trim();
        for (int index = 0; index < form.Options.Count; index++)
        {
            FieldOptionAnswer answer = form.Options[index];
            TOption? option = field.Options.SingleOrDefault(item => item.Id != 0 && item.Id == answer.Id);
            if (option is null)
                field.Options.Add(option = new TOption());

            option.Name = answer.Name.Trim();
            option.Position = index + 1;
        }
    }

    /// <summary>The value <paramref name="form" /> gives for the field, whose options are loaded; refuses with <see cref="Refusal.InvalidFieldValue" /> when it answers for another kind.</summary>
    public static FieldAnswer Accept<TOption>(this IValueField<TOption> field, FieldAnswerFormBase form) where TOption : IFieldOption
    {
        FieldAnswer answer = form.ToAnswer();
        field.RequireFit(answer);
        return answer;
    }

    /// <summary>Refuses with <see cref="Refusal.InvalidFieldValue" /> when <paramref name="answer" /> holds a value the field, whose options are loaded, cannot have.</summary>
    public static void RequireFit<TOption>(this IValueField<TOption> field, FieldAnswer answer) where TOption : IFieldOption
    {
        bool isForeign = !answer.IsEmpty && !answer.Fits(field.Kind);
        if (isForeign || answer.OptionId is { } optionId && field.Options.All(option => option.Id != optionId))
            throw new RefusedException(Refusal.InvalidFieldValue);
    }

    /// <summary><paramref name="fields" /> with their options loaded, in the order they are offered.</summary>
    public static IQueryable<TField> WithOptions<TField, TOption>(this IQueryable<TField> fields) where TField : class, IValueField<TOption> where TOption : class, IFieldOption =>
        fields.Include(field => field.Options.OrderBy(option => option.Position).ThenBy(option => option.Id));

    /// <summary>Refuses with <see cref="Refusal.DuplicateFieldName" /> when one of <paramref name="siblings" /> other than <paramref name="field" /> is named <paramref name="name" />.</summary>
    public static async Task RequireFreeNameAsync<TField>(this IQueryable<TField> siblings, TField field, string name, CancellationToken cancellationToken) where TField : class, INamed
    {
        long fieldId = field.Id;
        if (await siblings.Where(other => other.Id != fieldId).WhereNameIs(other => other.Name, name).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.DuplicateFieldName);
    }

    /// <summary>Refuses with <see cref="Refusal.MissingFieldOptions" /> a Dropdown without options, and with <see cref="Refusal.FieldOptionsOutsideDropdown" /> another kind with some.</summary>
    public static void RequireOptionsFit(this CustomFieldKind kind, int optionCount)
    {
        if (kind == CustomFieldKind.Dropdown && optionCount == 0)
            throw new RefusedException(Refusal.MissingFieldOptions);

        if (kind != CustomFieldKind.Dropdown && optionCount > 0)
            throw new RefusedException(Refusal.FieldOptionsOutsideDropdown);
    }
}

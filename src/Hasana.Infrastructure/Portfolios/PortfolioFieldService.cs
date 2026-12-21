using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Portfolios;

internal sealed class PortfolioFieldService(HasanaDbContext db, IVisibility visibility, IPortfolioAccess access) : IPortfolioFieldService
{
    public async Task<long> CreateFieldAsync(NewPortfolioFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        PortfolioField? field = null;
        await access.ChangeAsync(form.PortfolioId, async portfolio =>
        {
            field = new() { PortfolioId = portfolio.Id, Name = form.Name.Trim(), Kind = form.Kind };
            field.OfferOptions(form.OptionNames);
            await RequireFreeNameAsync(field, field.Name, cancellationToken);
            field.Position = (await FieldsOf(portfolio.Id).MaxAsync(other => (int?)other.Position, cancellationToken) ?? 0) + 1;
            db.PortfolioFields.Add(field);
        }, cancellationToken);
        return field!.Id;
    }

    public async Task EditFieldAsync(EditPortfolioFieldForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeFieldAsync(form.FieldId, async field =>
        {
            await RequireFreeNameAsync(field, form.Name.Trim(), cancellationToken);
            field.Edit(form);
        }, cancellationToken);
    }

    public Task MoveFieldAsync(MovePortfolioFieldForm form, CancellationToken cancellationToken) =>
        ChangeFieldAsync(form.FieldId, async field =>
        {
            List<PortfolioField> fields = await FieldsOf(field.PortfolioId).OrderBy(other => other.Position).ThenBy(other => other.Id).ToListAsync(cancellationToken);
            fields.Move(field, form.Places);
        }, cancellationToken);

    public Task DeleteFieldAsync(long fieldId, CancellationToken cancellationToken) =>
        ChangeFieldAsync(fieldId, field =>
        {
            db.PortfolioFields.Remove(field);
            return Task.CompletedTask;
        }, cancellationToken);

    public async Task SetValueAsync(PortfolioFieldValueForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeFieldAsync(form.FieldId, async field =>
        {
            FieldAnswer answer = field.Accept(form);
            PortfolioItem item = await FindReadableItemAsync(field, form.ItemId, cancellationToken);
            PortfolioFieldValue? value = item.Values.SingleOrDefault(other => other.PortfolioFieldId == field.Id);
            if (answer.IsEmpty)
            {
                if (value is not null)
                    item.Values.Remove(value);

                return;
            }

            if (value is null)
                item.Values.Add(value = new PortfolioFieldValue { PortfolioField = field });

            value.Set(answer);
        }, cancellationToken);
    }

    private IQueryable<PortfolioField> FieldsOf(long portfolioId) => db.PortfolioFields.Where(field => field.PortfolioId == portfolioId);

    /// <summary>
    ///     The item with <paramref name="itemId" /> of <paramref name="field" />'s portfolio, tracked with its value for the field; refuses with
    ///     <see cref="Refusal.PortfolioItemNotListed" /> unless the caller may read what it lists.
    /// </summary>
    private async Task<PortfolioItem> FindReadableItemAsync(PortfolioField field, long itemId, CancellationToken cancellationToken)
    {
        IQueryable<PortfolioItem> hidden = access.HiddenItemsOf(field.PortfolioId, await visibility.GetScopeAsync(cancellationToken));
        return await db.PortfolioItems.Include(item => item.Values.Where(value => value.PortfolioFieldId == field.Id))
                   .Where(item => item.PortfolioId == field.PortfolioId && !hidden.Any(other => other.Id == item.Id))
                   .SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken)
               ?? throw new RefusedException(Refusal.PortfolioItemNotListed);
    }

    /// <summary>
    ///     Runs <paramref name="change" /> on the field with <paramref name="fieldId" />, tracked with its options, as <see cref="IPortfolioAccess.ChangeAsync" /> runs
    ///     one on its portfolio; refuses with <see cref="Refusal.UnknownField" /> unless the caller may read that portfolio.
    /// </summary>
    private async Task ChangeFieldAsync(long fieldId, Func<PortfolioField, Task> change, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long portfolioId = await db.Portfolios.Where(scope.Portfolios).Where(portfolio => portfolio.Fields.Any(field => field.Id == fieldId))
                               .Select(portfolio => (long?)portfolio.Id).SingleOrDefaultAsync(cancellationToken)
                           ?? throw new RefusedException(Refusal.UnknownField);
        await access.ChangeAsync(portfolioId, async _ =>
        {
            PortfolioField field = await FieldsOf(portfolioId).WithOptions<PortfolioField, PortfolioFieldOption>().SingleOrDefaultAsync(candidate => candidate.Id == fieldId, cancellationToken)
                                   ?? throw new RefusedException(Refusal.UnknownField);
            await change(field);
        }, cancellationToken);
    }

    /// <summary>Refuses with <see cref="Refusal.DuplicateFieldName" /> when another field of <paramref name="field" />'s portfolio is named <paramref name="name" />.</summary>
    private async Task RequireFreeNameAsync(PortfolioField field, string name, CancellationToken cancellationToken)
    {
        if (await FieldsOf(field.PortfolioId).Where(other => other.Id != field.Id).WhereNameIs(other => other.Name, name).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.DuplicateFieldName);
    }
}

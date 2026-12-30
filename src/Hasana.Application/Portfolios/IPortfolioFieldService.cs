using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Portfolios;

/// <summary>
///     The Portfolio fields of portfolios and the values they give the portfolio's items. Every change asks that the caller works on the owning team's projects,
///     else refuses with <see cref="Refusal.PortfolioChangeNotAllowed" />; a field of a portfolio the caller may not read is <see cref="Refusal.UnknownField" />.
/// </summary>
[RemoteService]
public interface IPortfolioFieldService
{
    /// <summary>
    ///     Creates a field after a portfolio's others and answers its id; refuses with <see cref="Refusal.UnknownPortfolio" />, with
    ///     <see cref="Refusal.MissingFieldOptions" />, with <see cref="Refusal.FieldOptionsOutsideDropdown" />, with <see cref="Refusal.TooManyFieldOptions" /> and with <see cref="Refusal.DuplicateFieldName" /> for a name another of its fields has.
    /// </summary>
    Task<long> CreateFieldAsync(NewPortfolioFieldForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Renames a field and renames, reorders and adds to a Dropdown's options; refuses with <see cref="Refusal.FieldOptionRemoved" /> and, when it adds
    ///     options past the limit, with <see cref="Refusal.TooManyFieldOptions" />.
    /// </summary>
    Task EditFieldAsync(EditPortfolioFieldForm form, CancellationToken cancellationToken);

    /// <summary>Moves a field earlier or later among its portfolio's fields.</summary>
    Task MoveFieldAsync(MovePortfolioFieldForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a field for good, with the values it has.</summary>
    Task DeleteFieldAsync(long fieldId, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets the value an item has for a field of the portfolio listing it, or clears it when the form has none, leaving the item itself and its values in other
    ///     portfolios as they are; refuses with <see cref="Refusal.PortfolioItemNotListed" /> for an item the portfolio does not list or the caller may not read,
    ///     and with <see cref="Refusal.InvalidFieldValue" />.
    /// </summary>
    Task SetValueAsync(PortfolioFieldValueForm form, CancellationToken cancellationToken);
}

using Hasana.Application.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>What setting a Portfolio field on one of the portfolio's items asks.</summary>
public sealed class PortfolioFieldValueForm : FieldAnswerFormBase
{
    /// <summary>The id of the item, as its row in the portfolio gives it.</summary>
    public long ItemId { get; set; }
}

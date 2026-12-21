using Hasana.Application.Positions;

namespace Hasana.Application.Portfolios;

/// <summary>What reordering a portfolio's fields asks: the field and how many places later it moves, or earlier when negative.</summary>
public sealed class MovePortfolioFieldForm : MoveByPlacesFormBase
{
    public long FieldId { get; set; }
}

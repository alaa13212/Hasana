using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>What creating a Portfolio field asks, with the portfolio that gets it.</summary>
public sealed class NewPortfolioFieldForm : NewFieldFormBase
{
    public long PortfolioId { get; set; }

    [PortfolioFieldKind(Refusal.UnknownFieldKind)]
    public override CustomFieldKind Kind { get; set; } = CustomFieldKind.Text;
}

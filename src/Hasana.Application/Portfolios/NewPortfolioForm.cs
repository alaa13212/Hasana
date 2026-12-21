using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;

namespace Hasana.Application.Portfolios;

/// <summary>What creating a portfolio asks; its members become its Portfolio members.</summary>
public sealed class NewPortfolioForm : NewItemFormBase
{
    [ValidDisplayName(Refusal.MissingPortfolioName)]
    public override string Name { get; set; } = string.Empty;
}

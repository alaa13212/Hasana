using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Validation;

/// <summary>The answer is a kind that a Portfolio field may have.</summary>
public sealed class PortfolioFieldKindAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is CustomFieldKind kind && CustomFieldKindExtensions.PORTFOLIO_KINDS.Contains(kind);
}

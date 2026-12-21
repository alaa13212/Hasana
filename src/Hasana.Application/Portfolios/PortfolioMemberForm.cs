using Hasana.Application.People;

namespace Hasana.Application.Portfolios;

/// <summary>What adding or removing a Portfolio member asks.</summary>
public sealed class PortfolioMemberForm : MemberFormBase
{
    public long PortfolioId { get; set; }
}

using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>One choice of a Dropdown Portfolio field.</summary>
[Index(nameof(PortfolioFieldId), nameof(Position))]
public sealed class PortfolioFieldOption : IFieldOption
{
    public long Id { get; set; }

    public long PortfolioFieldId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public int Position { get; set; }

    public PortfolioField PortfolioField { get; set; } = null!;
}

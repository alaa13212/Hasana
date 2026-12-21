using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>A named value the items of one portfolio may carry in it, such as a budget; no two fields of a portfolio share a name, ignoring case.</summary>
[Index(nameof(PortfolioId), nameof(Position))]
public sealed class PortfolioField : IValueField<PortfolioFieldOption>
{
    public long Id { get; set; }

    public long PortfolioId { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public CustomFieldKind Kind { get; set; }

    /// <summary>Where the field stands among its portfolio's fields, counting from 1.</summary>
    public int Position { get; set; }

    public Portfolio Portfolio { get; set; } = null!;

    /// <summary>The options of a Dropdown field, in the order they are offered; empty for the other kinds.</summary>
    public List<PortfolioFieldOption> Options { get; set; } = new();
}

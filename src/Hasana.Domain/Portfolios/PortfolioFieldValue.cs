using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Portfolios;

/// <summary>The value a portfolio gives one of its items for one of its fields; only the property of the field's kind is set.</summary>
[PrimaryKey(nameof(PortfolioItemId), nameof(PortfolioFieldId))]
[Index(nameof(PortfolioFieldId))]
public sealed class PortfolioFieldValue : IFieldAnswer
{
    public long PortfolioItemId { get; set; }

    public long PortfolioFieldId { get; set; }

    [StringLength(CustomField.MAX_TEXT_LENGTH)] public string? Text { get; private set; }

    public decimal? Number { get; private set; }

    public long? OptionId { get; private set; }

    public PortfolioItem PortfolioItem { get; set; } = null!;

    public PortfolioField PortfolioField { get; set; } = null!;

    /// <summary>The chosen option, whose deletion takes the value with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public PortfolioFieldOption? Option { get; set; }

    DateOnly? IFieldAnswer.Date => null;

    int? IFieldAnswer.Seconds => null;

    /// <summary>Replaces the value with <paramref name="answer" />.</summary>
    public void Set(FieldAnswer answer) => (Text, Number, OptionId, _, _) = answer;
}

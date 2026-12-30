using Hasana.Domain.Portfolios;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Portfolios;

/// <summary>The value an item of a portfolio has for one of its Portfolio fields; only the part of the field's kind is set.</summary>
public sealed record PortfolioFieldAnswer(long FieldId, string? Text, decimal? Number, long? OptionId) : IFieldAnswer
{
    DateOnly? IFieldAnswer.Date => null;

    int? IFieldAnswer.Seconds => null;

    /// <summary>The <paramref name="answers" /> once <paramref name="form" /> sets one of them.</summary>
    public static IReadOnlyList<PortfolioFieldAnswer> With(IReadOnlyList<PortfolioFieldAnswer> answers, PortfolioFieldValueForm form) =>
    [
        .. answers.Where(answer => answer.FieldId != form.FieldId),
        new PortfolioFieldAnswer(form.FieldId, form.Text.Trim() is { Length: > 0 } text ? text : null, form.Number, form.OptionId),
    ];

    /// <summary>The answer <paramref name="value" /> holds.</summary>
    public static PortfolioFieldAnswer From(PortfolioFieldValue value) => new(value.PortfolioFieldId, value.Text, value.Number, value.OptionId);
}

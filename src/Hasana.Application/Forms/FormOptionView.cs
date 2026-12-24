using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>One answer a question offers: its words, or for a yes or no question which of the two it is, its words then empty.</summary>
public sealed record FormOptionView(long Id, string Name, bool? IsYes = null)
{
    /// <summary>The options of <paramref name="question" />, in the order they are offered.</summary>
    public static IReadOnlyList<FormOptionView> ListOf(FormQuestion question) => question.Options.OrderBy(option => option.Position)
        .Select(option => new FormOptionView(option.Id, option.Name, option.IsYes))
        .ToList();
}

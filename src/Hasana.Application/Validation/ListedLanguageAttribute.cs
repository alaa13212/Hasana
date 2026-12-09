using Hasana.Application.Refusals;
using Hasana.Domain.Localisation;

namespace Hasana.Application.Validation;

/// <summary>The answer is one of the languages in <see cref="Language.LISTED" />.</summary>
public sealed class ListedLanguageAttribute() : RefusalAttributeBase(Refusal.UnlistedLanguage)
{
    public override bool IsValid(object? value) => value is Language language && Language.LISTED.Contains(language);
}

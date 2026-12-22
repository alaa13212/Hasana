using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words of a choice in a list of people to pick from.</summary>
public static class PersonChoiceText
{
    /// <summary>The name and email of the person <paramref name="choice" /> finds, or the words of <paramref name="noneKey" />.</summary>
    public static string PersonChoice(this IStringLocalizer<Strings> localizer, PersonAmong choice, string noneKey) =>
        choice.People?.FirstOrDefault(person => person.Id == choice.PersonId) is { } found ? localizer.OptionText(new OptionWords("PersonAndEmail", found.Name), found.Email) : localizer[noneKey];
}

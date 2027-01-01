using System.Globalization;
using Hasana.Application.Filtering;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What words typed in the filter menu find.</summary>
public static class FilterFindingText
{
    private const string NAME_KEY = "words";

    private static readonly char[] COMMAS = [',', '،'];

    /// <summary>
    ///     The fields and values <paramref name="words" /> find among those of <paramref name="searched" />: the values of the open field, then the others with the nearest first,
    ///     and tasks or projects with those words in the name last.
    /// </summary>
    public static IReadOnlyList<FilterFinding> Find(this IStringLocalizer<Strings> localizer, string words, FilterSearched searched)
    {
        (FilterEditorSetup setup, Func<FilterFieldOption, FilterCondition?> placedOn) = searched;
        string[] typed = words.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        HashSet<FilterValueType> types = new();
        List<(FilterNearness Nearness, FilterFinding Finding)> found = new();
        foreach (FilterFieldOption field in setup.MenuFields)
        {
            FilterCondition? placed = placedOn(field);
            FilterCondition condition = placed ?? field.ToCondition();
            string name = localizer.FieldText(field, setup.Choices);
            string names = $"{name} {localizer.OtherWordsOf(field)}";
            List<string> rest = typed.Where(word => !names.HoldsWords(word)).ToList();
            bool isNamed = rest.Count < typed.Length;
            bool isWellNamed = isNamed && typed.Except(rest).All(word => StartsWordOf(names, word));
            bool isFlag = FilterFields.KindOf(condition) == FilterFieldKind.Flag;
            FilterValueType type = FilterFields.ShapeOf(condition).ValueType;
            bool isFirstOfType = !isFlag && (type == FilterValueType.Option || types.Add(type));
            bool isSearched = isFirstOfType || field == searched.Open;
            bool isSearchedByName = isNamed && (isFlag || rest.Count > 0);

            if (rest.Count == 0 && !isFlag)
                found.Add((isWellNamed ? FilterNearness.NamedField : FilterNearness.LikeField, new FilterFinding(FieldLine(field, name) with { Group = localizer["FilterFields"] }, field)));

            if (!isSearched && !isSearchedByName)
                continue;

            FilterNearness nearness = !isNamed || (rest.Count == 0 && !isFlag) ? FilterNearness.LikeValue : isWellNamed ? FilterNearness.NamedValue : FilterNearness.LikeField;
            List<(FilterNearness Nearness, FilterValueOption Option)> values = localizer.SearchedOptions(typed, (condition, setup))
                .Where(option => (isSearched && Holds(option, typed)) || (isSearchedByName && Holds(option, rest)))
                .Select(option => (Nearness: !isFlag && IsCalled(option, words) ? FilterNearness.SameValue : nearness, Option: option))
                .OrderBy(value => value.Nearness).ThenBy(value => setup.IsFromElsewhere(condition, value.Option.Key)).ToList();
            found.AddRange(values.Select(value => (values[0].Nearness, new FilterFinding(localizer.ValueLine((field, name), value.Option.ToMenuOption(placed is not null && value.Option.IsIn(placed))), field) { Value = value.Option })));
        }

        List<FilterFinding> ordered = found.OrderByDescending(item => item.Finding.Value is not null && item.Finding.Field == searched.Open).ThenBy(item => item.Nearness).Select(item => item.Finding).ToList();
        return words.Length <= FilterRules.MAX_VALUE_LENGTH ? [.. ordered, localizer.NameFinding(words, setup.Of)] : ordered;
    }

    /// <summary>The line of the menu that opens <paramref name="field" />, called <paramref name="name" />.</summary>
    public static FilterMenuOption FieldLine(FilterFieldOption field, string name) => new(field.Key, name) { IsField = true, Icon = FilterFieldLook.Of(field).Icon };

    /// <summary>The values of the field <paramref name="asked" /> about, with the counted days for a number <paramref name="typed" />.</summary>
    private static IEnumerable<FilterValueOption> SearchedOptions(this IStringLocalizer<Strings> localizer, string[] typed, (FilterCondition Condition, FilterEditorSetup Setup) asked)
    {
        (FilterCondition condition, FilterEditorSetup setup) = asked;
        IReadOnlyList<FilterValueOption> options = localizer.OptionsOf(condition, setup);
        if (FilterFields.KindOf(condition) == FilterFieldKind.Date)
        {
            foreach (string word in typed)
            {
                if (int.TryParse(word, NumberStyles.None, CultureInfo.CurrentCulture, out int count))
                    return localizer.CountedOptions(count);
            }
        }

        return condition.Field != FilterField.Assignee ? options : options.Select(option => option.Key == FilterPickExtensions.NONE_KEY ? option with { OtherWords = localizer["FilterWordsUnassigned"] } : option);
    }

    /// <summary>Further words that name <paramref name="field" />; null for none.</summary>
    private static string? OtherWordsOf(this IStringLocalizer<Strings> localizer, FilterFieldOption field) =>
        field.Field is FilterField.Late or FilterField.ProjectLate ? localizer["FilterWordsLate"].Value : null;

    private static bool Holds(FilterValueOption option, IEnumerable<string> words) => words.All(word => option.Text.HoldsWords(word) || option.OtherWords.HoldsWords(word));

    /// <summary>Whether <paramref name="words" /> are the whole name of <paramref name="option" />, or one of its others.</summary>
    private static bool IsCalled(FilterValueOption option, string words) =>
        (option.OtherWords?.Split(COMMAS, StringSplitOptions.TrimEntries) ?? []).Prepend(option.Text).Any(name => name.Length == words.Length && name.StartsWithWords(words));

    private static bool StartsWordOf(string names, string word) => names.Split(' ').Any(part => part.StartsWithWords(word));

    private static FilterMenuOption ValueLine(this IStringLocalizer<Strings> localizer, (FilterFieldOption Option, string Name) field, FilterMenuOption value) => value with
    {
        Key = $"{field.Option.Key}-{value.Key}",
        Group = field.Name,
        GroupIcon = FilterFieldLook.Of(field.Option).Icon,
        Label = localizer["FilterFieldValue", field.Name.Isolated(), value.Text.Isolated()],
    };

    private static FilterFinding NameFinding(this IStringLocalizer<Strings> localizer, string words, FilterOf of)
    {
        FilterFieldOption name = new(of == FilterOf.Projects ? FilterField.ProjectName : FilterField.Name);
        FilterCondition condition = name.ToCondition();
        condition.Values = [words];
        return new FilterFinding(new FilterMenuOption(NAME_KEY, localizer["FilterNameContains", words.Isolated()]) { Icon = FilterFieldLook.Of(name).Icon }, name) { Condition = condition };
    }
}

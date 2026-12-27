using Hasana.Application.People;
using Hasana.Server.Client.Calendar;

namespace Hasana.Server.Client.Components;

/// <summary>Whom an "@" in a text names, the best match first, the <paramref name="Words" /> that do so with their "@", and the <paramref name="Rest" /> of the text without them.</summary>
public sealed record TypedPerson(IReadOnlyList<PersonSummary> Matches, string Words, string Rest)
{
    /// <summary>The sign a name follows.</summary>
    public const char MARK = '@';

    private const char SPACE = ' ';

    /// <summary>The most words of a text read as one name.</summary>
    private const int MAX_WORDS = 4;

    /// <summary>The person named.</summary>
    public PersonSummary Person => Matches[0];

    /// <summary>Reads the first "@" in <paramref name="text" /> that starts a word and is followed by the start of a name among <paramref name="people" />; null for none.</summary>
    public static TypedPerson? Read(string text, IReadOnlyList<PersonSummary> people)
    {
        string[] words = text.Split(SPACE, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (int start = 0; start < words.Length; start++)
        {
            if (words[start].Length < 2 || words[start][0] != MARK)
                continue;

            for (int count = Math.Min(MAX_WORDS, words.Length - start); count > 0; count--)
            {
                string named = string.Join(SPACE, words[start..(start + count)]);
                IReadOnlyList<PersonSummary> matches = MatchesOf(named[1..], people);
                if (matches.Count > 0)
                    return new TypedPerson(matches, named, string.Join(SPACE, words[..start].Concat(words[(start + count)..])));
            }
        }

        return null;
    }

    /// <summary>The words that name <paramref name="person" /> alone.</summary>
    public static string WordsFor(PersonSummary person) => MARK + person.Name;

    /// <summary>Those of <paramref name="people" /> whose name, or a later word of it, starts with <paramref name="typed" />: a whole name first, then first names, then the others.</summary>
    public static IReadOnlyList<PersonSummary> MatchesOf(string typed, IReadOnlyList<PersonSummary> people)
    {
        string folded = DateWords.Fold(typed);
        return people.Select(person => (Person: person, Name: DateWords.Fold(person.Name)))
            .Where(item => $"{SPACE}{item.Name}".Contains($"{SPACE}{folded}", StringComparison.Ordinal))
            .OrderByDescending(item => item.Name.Equals(folded, StringComparison.Ordinal))
            .ThenByDescending(item => item.Name.StartsWith(folded, StringComparison.Ordinal))
            .Select(item => item.Person)
            .ToList();
    }
}

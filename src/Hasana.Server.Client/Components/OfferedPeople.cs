using Hasana.Application.People;

namespace Hasana.Server.Client.Components;

/// <summary>The people a line may go to while its last words are an "@" and what is typed of a name, and those <paramref name="Words" />.</summary>
public sealed record OfferedPeople(IReadOnlyList<PersonSummary> People, string Words)
{
    private const char SPACE = ' ';

    /// <summary>Whether no letter of a name is typed yet, which offers everybody.</summary>
    public bool IsEverybody => Words.Length == 1;

    /// <summary>
    ///     Whom <paramref name="text" /> may go to: everybody after a bare "@", its maker first, and those a started name fits when they are several. Null when nobody is being named, or
    ///     an earlier "@" names somebody.
    /// </summary>
    public static OfferedPeople? Read(string text, TypedTaskReading reading)
    {
        int mark = text.LastIndexOf(TypedPerson.MARK);
        if (mark < 0 || text[^1] == SPACE || (mark > 0 && text[mark - 1] != SPACE))
            return null;

        string words = text[mark..];
        IReadOnlyList<PersonSummary> people = reading.Reach.People;
        if (people.Count == 0 || reading.Kept.Contains(words) || TypedPerson.Read(text[..mark], people) is not null)
            return null;

        if (words.Length == 1)
            return new OfferedPeople(people.OrderByDescending(person => person.Id == reading.MakerId).ToList(), words);

        IReadOnlyList<PersonSummary> matches = TypedPerson.MatchesOf(words[1..], people);
        return matches.Count > 1 ? new OfferedPeople(matches, words) : null;
    }

    /// <summary><paramref name="text" />, which they were read of, naming <paramref name="person" />, ready for more words.</summary>
    public string Name(PersonSummary person, string text) => $"{text[..^Words.Length]}{TypedPerson.WordsFor(person)}{SPACE}";
}

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>The plain form of a text of Asana with a mark, which Markdown reads as a word, in place of each address that stands for a person mentioned.</summary>
internal sealed class MarkedMentions
{
    private const string NUMBER_GROUP = "number";

    private const char FIRST_MARK = '\uE000';

    private readonly char _mark;

    private readonly IReadOnlyList<AsanaPerson> _mentioned;

    /// <summary>The marked text; empty for no text.</summary>
    public string Text { get; }

    private MarkedMentions(string plain, IReadOnlyList<Place> places)
    {
        _mark = Enumerable.Range(FIRST_MARK, char.MaxValue - FIRST_MARK).Select(code => (char)code).First(character => !plain.Contains(character));
        _mentioned = places.Select(place => place.Person).ToList();
        StringBuilder text = new();
        int read = 0;
        for (int index = 0; index < places.Count; index++)
        {
            text.Append(plain, read, places[index].Start - read).Append(_mark).Append(index.ToInvariantString()).Append(_mark);
            read = places[index].Start + places[index].Length;
        }

        Text = text.Append(plain, read, plain.Length - read).ToString();
    }

    /// <summary>The plain form of <paramref name="writing" />, marked where its rich one mentions a person.</summary>
    public static MarkedMentions In(AsanaWriting writing)
    {
        string plain = writing.Plain ?? string.Empty;
        IReadOnlyList<AsanaHtmlPiece> pieces = AsanaHtmlPiece.ListOf(writing.Html);
        if (pieces.All(piece => piece.Mentioned is null))
            return new MarkedMentions(plain, []);

        Rendering[] renderings = [Rendering.Of(pieces, piece => piece.Address ?? piece.Words), Rendering.Of(pieces, piece => piece.Words)];
        List<Place> places = new();
        foreach (string address in renderings[0].Mentions.Select(mention => mention.Address).Distinct())
        {
            List<int> inPlain = StartsOf(address, plain);
            Rendering rendering = renderings.FirstOrDefault(candidate => StartsOf(address, candidate.Text).Count == inPlain.Count, renderings[0]);
            Dictionary<int, AsanaPerson> mentions = rendering.Mentions.Where(mention => mention.Address == address).ToDictionary(mention => mention.Start, mention => mention.Person);
            places.AddRange(StartsOf(address, rendering.Text).Zip(inPlain).Where(pair => mentions.ContainsKey(pair.First)).Select(pair => new Place(pair.Second, address.Length, mentions[pair.First])));
        }

        return new MarkedMentions(plain, WithoutOverlaps(places));
    }

    /// <summary><paramref name="markdown" />, made of the marked text or a part of it, with each mark as a Mention of who its person is among <paramref name="people" />, or as an @ and the name Asana gives.</summary>
    public string Write(string markdown, IReadOnlyDictionary<string, long> people)
    {
        if (_mentioned.Count == 0)
            return markdown;

        return Regex.Replace(markdown, $@"{_mark}(?<{NUMBER_GROUP}>\d+){_mark}", mark =>
        {
            AsanaPerson person = _mentioned[int.Parse(mark.Groups[NUMBER_GROUP].Value, CultureInfo.InvariantCulture)];
            return people.TryGetValue(person.Gid, out long id) ? new MentionLink(MentionKind.Person, id).ToMarkdown() : $"@{person.Name.AsPlainName()}".ToMarkdownLine();
        }, RegexOptions.CultureInvariant).KeepExclamationMarks();
    }

    /// <summary>Where <paramref name="address" /> starts in <paramref name="text" />, each time.</summary>
    private static List<int> StartsOf(string address, string text)
    {
        List<int> starts = new();
        for (int start = text.IndexOf(address, StringComparison.Ordinal); start >= 0; start = text.IndexOf(address, start + address.Length, StringComparison.Ordinal))
            starts.Add(start);

        return starts;
    }

    private static List<Place> WithoutOverlaps(List<Place> places)
    {
        List<Place> apart = new();
        foreach (Place place in places.OrderBy(place => place.Start).ThenByDescending(place => place.Length))
        {
            if (apart.Count == 0 || place.Start >= apart[^1].Start + apart[^1].Length)
                apart.Add(place);
        }

        return apart;
    }

    /// <summary>A stretch of the plain text that stands for a person.</summary>
    private readonly record struct Place(int Start, int Length, AsanaPerson Person);

    /// <summary>The rich text as one plain text, and where in it each mention's address starts.</summary>
    private sealed record Rendering(string Text, IReadOnlyList<(int Start, string Address, AsanaPerson Person)> Mentions)
    {
        /// <summary>The <paramref name="pieces" /> joined, each mention as its address and any other piece as <paramref name="textOf" /> answers.</summary>
        public static Rendering Of(IReadOnlyList<AsanaHtmlPiece> pieces, Func<AsanaHtmlPiece, string> textOf)
        {
            StringBuilder text = new();
            List<(int Start, string Address, AsanaPerson Person)> mentions = new();
            foreach (AsanaHtmlPiece piece in pieces)
            {
                if (piece.Mentioned is { } person)
                    mentions.Add((text.Length, piece.Address!, person));

                text.Append(piece.Mentioned is null ? textOf(piece) : piece.Address);
            }

            return new Rendering(text.ToString(), mentions);
        }
    }
}

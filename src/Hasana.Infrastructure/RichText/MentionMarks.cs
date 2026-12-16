using System.Text;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>The characters that stand in a text for a private item of each kind and around the name of an item, none of which the texts they were made for hold.</summary>
internal sealed class MentionMarks
{
    private const int FIRST = 0xF0000;

    private static readonly int KIND_COUNT = Enum.GetValues<MentionKind>().Length;

    private readonly Rune[] _marks;

    /// <summary>The mark before the name of an item.</summary>
    public string NameStart => _marks[KIND_COUNT].ToString();

    /// <summary>The mark after the name of an item.</summary>
    public string NameEnd => _marks[KIND_COUNT + 1].ToString();

    private MentionMarks(Rune[] marks)
    {
        _marks = marks;
    }

    /// <summary>The marks to use in texts that hold <paramref name="texts" />.</summary>
    public static MentionMarks Avoiding(IEnumerable<string> texts)
    {
        HashSet<int> taken = texts.SelectMany(text => text.EnumerateRunes()).Select(rune => rune.Value).Where(value => value >= FIRST).ToHashSet();
        int count = KIND_COUNT + 2;
        return new MentionMarks(Enumerable.Range(FIRST, taken.Count + count).Where(value => !taken.Contains(value)).Take(count).Select(value => new Rune(value)).ToArray());
    }

    /// <summary>The mark of a private item of <paramref name="kind" />.</summary>
    public string Of(MentionKind kind) => _marks[(int)kind].ToString();

    /// <summary>Whether <paramref name="rune" /> is the mark of a private item, and of which kind.</summary>
    public bool TryKindOf(Rune rune, out MentionKind kind)
    {
        int index = IndexOf(rune);
        kind = (MentionKind)index;
        return index >= 0 && index < KIND_COUNT;
    }

    /// <summary>Whether <paramref name="rune" /> is the mark before the name of an item.</summary>
    public bool IsNameStart(Rune rune) => IndexOf(rune) == KIND_COUNT;

    /// <summary>Whether <paramref name="rune" /> is the mark after the name of an item.</summary>
    public bool IsNameEnd(Rune rune) => IndexOf(rune) == KIND_COUNT + 1;

    private int IndexOf(Rune rune) => rune.Value < FIRST ? -1 : Array.IndexOf(_marks, rune);
}

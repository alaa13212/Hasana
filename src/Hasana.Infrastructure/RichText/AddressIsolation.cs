using System.Text;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>Isolates left to right the web addresses typed into the text of one line, and drops emphasis that Markdown reads inside one.</summary>
internal sealed class AddressIsolation
{
    private const char BREAK = ' ';

    private readonly StringBuilder _read = new();
    private readonly List<EmphasisMark> _marks = new();
    private readonly Dictionary<Inline, (int Start, int End)> _places = new();
    private readonly List<ContainerInline> _inner = new();
    private readonly Queue<(int Start, int End)> _addresses = new();

    private string _text = string.Empty;

    private AddressIsolation()
    {
    }

    /// <summary>Isolates the addresses in <paramref name="line" />, those in the text of its links included.</summary>
    public static void Isolate(ContainerInline line)
    {
        AddressIsolation isolation = new();
        isolation.Read(line);
        isolation._text = isolation._read.ToString();
        isolation.FindAddresses();
        if (isolation._addresses.Count > 0)
            isolation.Rewrite(line);

        foreach (ContainerInline inner in isolation._inner)
            Isolate(inner);
    }

    /// <summary>The words of a piece of plain text; null for any other part of a line.</summary>
    public static string? TextOf(Inline part) => part switch
    {
        LiteralInline literal => literal.Content.ToString(),
        HtmlEntityInline entity => entity.Transcoded.ToString(),
        _ => null,
    };

    /// <summary>Notes the text of <paramref name="line" /> with its emphasis marks as typed, and where each part stands in it.</summary>
    private void Read(ContainerInline line)
    {
        foreach (Inline part in line)
        {
            int start = _read.Length;
            if (part is EmphasisInline emphasis)
                ReadEmphasis(emphasis);
            else
            {
                if (part is ContainerInline inner)
                    _inner.Add(inner);

                _read.Append(TextOf(part) ?? BREAK.ToString());
            }

            _places[part] = (start, _read.Length);
        }
    }

    private void ReadEmphasis(EmphasisInline emphasis)
    {
        int opening = _marks.Count;
        int start = _read.Length;
        _marks.Add(default);
        _read.Append(emphasis.DelimiterChar, emphasis.DelimiterCount);
        Read(emphasis);
        int end = _read.Length;
        _read.Append(emphasis.DelimiterChar, emphasis.DelimiterCount);
        _marks[opening] = new EmphasisMark(start, end);
        _marks.Add(new EmphasisMark(end, start) { End = _read.Length });
    }

    /// <summary>Finds each address: it ends before the first mark of emphasis that reaches out of it, and keeps the emphasis that is whole in it.</summary>
    private void FindAddresses()
    {
        int next = 0;
        foreach (Range found in _text.WebAddresses())
        {
            int start = found.Start.Value;
            int end = found.End.Value;
            int kept = start;
            for (; next < _marks.Count && _marks[next].Start < end; next++)
            {
                EmphasisMark mark = _marks[next];
                if (mark.Start < start)
                    continue;

                if (mark.OtherStart < start || mark.OtherStart >= end)
                    end = mark.Start;
                else
                    kept = Math.Max(kept, mark.End);
            }

            _addresses.Enqueue((start, start + _text[start..end].LengthWithoutEndMarks(kept - start)));
        }
    }

    /// <summary>Writes the parts of <paramref name="line" /> again with each address that starts in it as one isolated part.</summary>
    private void Rewrite(ContainerInline line)
    {
        List<Inline> parts = line.ToList();
        foreach (Inline part in parts)
            part.Remove();

        foreach (Inline part in parts)
            Append(line, part);
    }

    private void Append(ContainerInline line, Inline part)
    {
        (int start, int end) = _places[part];
        if (part is EmphasisInline emphasis && _addresses.TryPeek(out (int Start, int End) inside) && inside.Start > start && inside.Start < end)
            Rewrite(emphasis);

        int position = start;
        while (_addresses.TryPeek(out (int Start, int End) address) && address.Start < end && position < end)
        {
            if (address.Start >= start)
            {
                AppendText(line, _text[position..address.Start]);
                IsolatedInline isolated = new(TextDirection.Ltr);
                isolated.AppendChild(new LiteralInline(_text[address.Start..address.End]));
                line.AppendChild(isolated);
            }

            position = Math.Min(address.End, end);
            if (address.End <= end)
                _addresses.Dequeue();
        }

        if (position == start)
            line.AppendChild(part);
        else
            AppendText(line, _text[position..end]);
    }

    private static void AppendText(ContainerInline line, string text)
    {
        if (text.Length > 0)
            line.AppendChild(new LiteralInline(text));
    }

    /// <summary>Where a mark that opens or closes emphasis stands, and the mark that pairs with it.</summary>
    private readonly record struct EmphasisMark(int Start, int OtherStart)
    {
        /// <summary>Where a closing mark ends; zero for an opening one.</summary>
        public int End { get; init; }
    }
}

using Hasana.Application.Extensions;
using Hasana.Application.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.RichText;

/// <summary>A stored text and its syntax tree.</summary>
/// <param name="IsGivenUp">Whether time ran out before the text was read; its tree is that of plain text.</param>
internal sealed record ReadText(string Markdown, MarkdownDocument Document, bool IsGivenUp = false)
{
    /// <summary>
    ///     Reads each of <paramref name="texts" />: first those that take little work, whatever the time, then the others within <paramref name="time" />, those that take
    ///     less work first; one not read by then is given up. Ends with <paramref name="cancellationToken" />.
    /// </summary>
    public static ReadText[] ReadAll(IReadOnlyList<string> texts, SlowReadTime time, CancellationToken cancellationToken)
    {
        ReadText[] read = new ReadText[texts.Count];
        List<int> left = Enumerable.Range(0, read.Length).Where(i => !IsReadInRound(0, i, cancellationToken)).ToList();
        if (left.Count > 0)
            time.Spend(ReadLeft, cancellationToken);

        return read;

        void ReadLeft(CancellationToken stop)
        {
            for (int round = 1; round < ParseWork.RoundCount; round++)
                left = left.Where(i => !IsReadOrGivenUp(round, i, stop)).ToList();
        }

        bool IsReadOrGivenUp(int round, int i, CancellationToken stop)
        {
            try
            {
                return IsReadInRound(round, i, stop);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                read[i] = read[i] with { IsGivenUp = true };
                return true;
            }
        }

        bool IsReadInRound(int round, int i, CancellationToken stop)
        {
            ParseWork work = ParseWork.InRound(round, stop);
            string text = texts[i];
            read[i] = new ReadText(text, text.ParseMarkdown(work));
            return !work.IsOver;
        }
    }
}

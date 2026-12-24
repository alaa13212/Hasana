using Hasana.Application.Extensions;
using Hasana.Application.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.RichText;

/// <summary>A stored text and its syntax tree.</summary>
/// <param name="IsGivenUp">Whether time ran out before the text was read, so its tree is that of plain text.</param>
internal sealed record ReadText(string Markdown, MarkdownDocument Document, bool IsGivenUp = false)
{
    /// <summary>
    ///     Reads each of <paramref name="texts" />: first those that take little work, whatever the time, then the others until <paramref name="deadline" /> is
    ///     cancelled; one not read by then is given up. Ends with <paramref name="cancellationToken" />.
    /// </summary>
    public static ReadText[] ReadAll(IReadOnlyList<string> texts, CancellationToken deadline, CancellationToken cancellationToken)
    {
        ReadText[] read = new ReadText[texts.Count];
        List<int> slow = new();
        for (int i = 0; i < read.Length; i++)
        {
            ParseWork work = ParseWork.Quick(cancellationToken);
            read[i] = new ReadText(texts[i], texts[i].ParseMarkdown(work));
            if (work.IsOver)
                slow.Add(i);
        }

        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(deadline, cancellationToken);
        foreach (int i in slow)
        {
            try
            {
                read[i] = read[i] with { Document = texts[i].ParseMarkdown(stop.Token) };
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                read[i] = read[i] with { IsGivenUp = true };
            }
        }

        return read;
    }
}

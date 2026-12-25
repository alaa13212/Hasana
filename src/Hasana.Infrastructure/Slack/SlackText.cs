using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Slack;

/// <summary>Writes messages as Slack reads them.</summary>
internal static class SlackText
{
    /// <summary>The most characters of a sentence.</summary>
    private const int MAX_SENTENCE_LENGTH = 1_000;

    /// <summary>The sentence of <paramref name="message" />, how many more notices it stands for and the start of what was written, each on lines of its own, then <paramref name="link" /> to it on the last.</summary>
    public static string Of(NoticeMessage message, SlackTextLink link)
    {
        IEnumerable<string> lines = new[] { message.Text.Sentence.CutTo(MAX_SENTENCE_LENGTH), message.Text.More, message.Text.Words }.OfType<string>().Where(line => line.Length > 0).Select(Escape);
        return string.Join('\n', [.. lines, $"<{Escape(link.Address)}|{Escape(link.Label)}>"]);
    }

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}

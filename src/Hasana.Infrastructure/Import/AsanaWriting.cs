using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A text in both forms Asana keeps: the plain one, which holds a web address where a person is mentioned, and the rich one, which names them; null for a form Asana did not give.</summary>
internal readonly record struct AsanaWriting(string? Plain, string? Html)
{
    /// <summary>The Asana users it mentions.</summary>
    public IEnumerable<AsanaPerson> Mentioned => AsanaHtmlPiece.ListOf(Html).Select(piece => piece.Mentioned).OfType<AsanaPerson>();

    /// <summary>The notes of a project, task or goal.</summary>
    public static AsanaWriting NotesOf(JsonObject record) => new(record["notes"].AsText(), record["html_notes"].AsText());

    /// <summary>The text of a story or status update.</summary>
    public static AsanaWriting TextOf(JsonObject record) => new(record["text"].AsText(), record["html_text"].AsText());
}

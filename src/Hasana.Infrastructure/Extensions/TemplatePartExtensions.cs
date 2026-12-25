using System.Text.Json;
using Hasana.Domain.ProjectTemplates;
using Hasana.RemoteService;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads and writes what the Forms and Rules in project templates hold.</summary>
internal static class TemplatePartExtensions
{
    /// <summary>What <paramref name="part" /> holds: the content of a Form, or what a Rule does.</summary>
    public static T Read<T>(this ProjectTemplatePart part) => JsonSerializer.Deserialize<T>(part.Content, RemoteJson.OPTIONS)!;

    /// <summary>What a part holds that <see cref="Read{T}" /> reads as <paramref name="content" />.</summary>
    public static string ToPartContent<T>(this T content) where T : class => JsonSerializer.Serialize(content, RemoteJson.OPTIONS);
}

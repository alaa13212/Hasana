using Hasana.Application.Refusals;
using System.Text.Json;
using Hasana.Server.Client.Localisation;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests.Extensions;

/// <summary>Calls tools of an MCP client with arguments written as objects.</summary>
internal static class McpClientCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Dictionary<string, object?> Args(object arguments) =>
        JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments))!;

    /// <summary>The text blocks of <paramref name="result" />, one after another.</summary>
    public static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text));

    /// <summary>The text of <paramref name="result" /> with the code alone of each refusal, without its sentence.</summary>
    public static string CodesOf(CallToolResult result) => Enum.GetValues<Refusal>().Aggregate(TextOf(result), (text, refusal) =>
    {
        string explained = $"{refusal}. {EnglishStrings.Of($"Refusal{refusal}")}";
        return text.Replace($"Refused: {explained}", $"Refused: {refusal}.").Replace($": {explained}", $": {refusal}");
    });

    /// <summary>Calls <paramref name="tool" /> and fails unless it succeeds.</summary>
    public static async Task CallOkAsync(this McpClient client, string tool, object arguments)
    {
        CallToolResult result = await client.CallToolAsync(tool, Args(arguments), cancellationToken: Ct);
        Assert.True(result.IsError != true, TextOf(result));
    }

    /// <summary>Makes <paramref name="call" /> and fails unless it is refused with <paramref name="expected" />.</summary>
    public static async Task AssertRefusedAsync(this McpClient client, Refusal expected, (string Tool, Dictionary<string, object?> Arguments) call)
    {
        CallToolResult refused = await client.CallToolAsync(call.Tool, call.Arguments, cancellationToken: Ct);
        Assert.Equal($"Refused: {expected}.", CodesOf(refused));
    }

    /// <summary>Calls <paramref name="tool" />, which must succeed, and reads its structured answer as <typeparamref name="T" />.</summary>
    public static async Task<T> ReadAsync<T>(this McpClient client, string tool, object arguments)
    {
        CallToolResult result = await client.CallToolAsync(tool, Args(arguments), cancellationToken: Ct);
        Assert.True(result.IsError != true, TextOf(result));
        return result.StructuredContent!.Value.Deserialize<T>(McpJsonUtilities.DefaultOptions)!;
    }
}

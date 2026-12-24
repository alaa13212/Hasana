using Hasana.Application.Refusals;
using System.Text.Json;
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

    /// <summary>Calls <paramref name="tool" /> and fails unless it succeeds.</summary>
    public static async Task CallOkAsync(this McpClient client, string tool, object arguments)
    {
        CallToolResult result = await client.CallToolAsync(tool, Args(arguments), cancellationToken: Ct);
        Assert.True(result.IsError != true, string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text)));
    }

    /// <summary>Makes <paramref name="call" /> and fails unless it is refused with <paramref name="expected" />.</summary>
    public static async Task AssertRefusedAsync(this McpClient client, Refusal expected, (string Tool, Dictionary<string, object?> Arguments) call)
    {
        CallToolResult refused = await client.CallToolAsync(call.Tool, call.Arguments, cancellationToken: Ct);
        Assert.Equal($"Refused: {expected}.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
    }

    /// <summary>Calls <paramref name="tool" />, which must succeed, and reads its structured answer as <typeparamref name="T" />.</summary>
    public static async Task<T> ReadAsync<T>(this McpClient client, string tool, object arguments)
    {
        CallToolResult result = await client.CallToolAsync(tool, Args(arguments), cancellationToken: Ct);
        Assert.True(result.IsError != true, string.Concat(result.Content.OfType<TextContentBlock>().Select(block => block.Text)));
        return result.StructuredContent!.Value.Deserialize<T>(McpJsonUtilities.DefaultOptions)!;
    }
}

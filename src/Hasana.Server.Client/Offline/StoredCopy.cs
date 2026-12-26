using System.Text.Json;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>An answer of Hasana as it is stored on this device.</summary>
/// <param name="At">When Hasana gave it.</param>
/// <param name="Json">The answer itself, as UTF-8 JSON.</param>
public sealed record StoredCopy(DateTimeOffset At, ReadOnlyMemory<byte> Json)
{
    /// <summary>The version of the answers this app reads.</summary>
    public static readonly string CURRENT = $"{typeof(Application.AssemblyMarker).Module.ModuleVersionId:N}{typeof(Domain.AssemblyMarker).Module.ModuleVersionId:N}";

    /// <summary>The copy the browser stored as <paramref name="kept" />; null when it cannot be read or another version of Hasana wrote it.</summary>
    public static StoredCopy? Read(KeptCopy kept) => kept.Answer is { } json && CopyLabel.Read(kept.Label) is { } label ? new StoredCopy(label.At, json) : null;

    /// <summary>The answer itself; the default when it cannot be read as <typeparamref name="TAnswer" />.</summary>
    public TAnswer? ReadAnswer<TAnswer>()
    {
        try
        {
            return JsonSerializer.Deserialize<TAnswer>(Json.Span, RemoteJson.OPTIONS);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

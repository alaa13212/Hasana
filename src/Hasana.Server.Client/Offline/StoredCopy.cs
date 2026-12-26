using System.Text.Json;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Offline;

/// <summary>An answer of Hasana as it is stored on this device, in the form that <paramref name="Version" /> of Hasana writes.</summary>
/// <param name="At">When Hasana gave it.</param>
/// <param name="Json">The answer itself.</param>
public sealed record StoredCopy(DateTimeOffset At, string Json, string Version)
{
    /// <summary>The version of the answers this app reads.</summary>
    public static readonly string CURRENT = $"{typeof(Application.AssemblyMarker).Module.ModuleVersionId:N}{typeof(Domain.AssemblyMarker).Module.ModuleVersionId:N}";

    /// <summary>The copy stored as <paramref name="text" />; null when it cannot be read or another version of Hasana wrote it.</summary>
    public static StoredCopy? Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<StoredCopy>(text) is { Json: not null } copy && copy.Version == CURRENT ? copy : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The answer itself; the default when it cannot be read as <typeparamref name="TAnswer" />.</summary>
    public TAnswer? ReadAnswer<TAnswer>()
    {
        try
        {
            return JsonSerializer.Deserialize<TAnswer>(Json, RemoteJson.OPTIONS);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

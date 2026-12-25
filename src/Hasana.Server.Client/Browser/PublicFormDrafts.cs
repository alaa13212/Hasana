using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.RemoteService;

namespace Hasana.Server.Client.Browser;

/// <summary>The half-filled Public forms of this browser, kept nowhere else.</summary>
public sealed class PublicFormDrafts(IBrowserStorage storage)
{
    private const string KEY_START = "hasana.form.";

    /// <summary>What was filled in at the link with <paramref name="key" />; null when nothing readable is kept.</summary>
    public async Task<PublicFormSubmission?> ReadAsync(Guid key)
    {
        if (await storage.GetAsync(KeyOf(key)) is not { } kept)
            return null;

        try
        {
            return JsonSerializer.Deserialize<PublicFormSubmission>(kept, RemoteJson.OPTIONS);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Keeps <paramref name="filled" /> in place of what was filled in before at the link with <paramref name="key" />; false when the browser blocks storage.</summary>
    public Task<bool> KeepAsync(Guid key, PublicFormSubmission filled) => storage.SetAsync(KeyOf(key), JsonSerializer.Serialize(filled, RemoteJson.OPTIONS));

    /// <summary>Forgets what was filled in at the link with <paramref name="key" />.</summary>
    public Task ForgetAsync(Guid key) => storage.RemoveAsync(KeyOf(key));

    private static string KeyOf(Guid key) => KEY_START + key;
}

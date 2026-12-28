using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>A file Asana keeps, at the <paramref name="Address" /> it hands out for a while.</summary>
internal sealed partial record AsanaFile(Uri Address)
{
    /// <summary>What tells the file from another in its place; null for an attached file, whose content never changes.</summary>
    public string? Version { get; private init; }

    /// <summary>The extension in the address, with its dot; empty when it shows none.</summary>
    public string Extension => PlainExtension().Match(Address.AbsolutePath).Value;

    /// <summary>The file the record <paramref name="attachment" /> names; null when it names none.</summary>
    public static AsanaFile? AttachedAs(JsonObject attachment) => attachment["download_url"].AsText() is { } address ? new AsanaFile(new Uri(address)) : null;

    /// <summary>The photo of <paramref name="user" /> in the smallest size that fills the largest copy of a Person picture, else in the largest smaller one; null when they have none.</summary>
    public static AsanaFile? PhotoOf(JsonObject user)
    {
        JsonObject? photo = user["photo"] as JsonObject;
        return Uri.TryCreate(photo?["image_1024x1024"].AsText() ?? photo?["image_128x128"].AsText(), UriKind.Absolute, out Uri? address)
            ? new AsanaFile(address) { Version = TokenHashes.Of(address.GetLeftPart(UriPartial.Path)) }
            : null;
    }

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,5}$")]
    private static partial Regex PlainExtension();
}

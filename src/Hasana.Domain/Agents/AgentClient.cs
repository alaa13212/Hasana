using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Agents;

/// <summary>
///     A program that asks to connect as people's agent: one that registered itself, or one known by the address of its
///     client metadata document.
/// </summary>
[Index(nameof(ClientId), IsUnique = true)]
public sealed class AgentClient
{
    public const int MAX_CLIENT_ID_LENGTH = 500;
    public const int MAX_NAME_LENGTH = 100;
    public const int MAX_RETURN_ADDRESSES = 5;

    public long Id { get; set; }

    /// <summary>The id the client names itself by: the one Hasana issued, or the address of its metadata document.</summary>
    [StringLength(MAX_CLIENT_ID_LENGTH)] public string ClientId { get; set; } = string.Empty;

    /// <summary>What the client calls itself.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The addresses the client may have a person sent back to.</summary>
    public string[] ReturnAddresses { get; set; } = [];

    /// <summary>Whether <see cref="ClientId" /> is the address of a client metadata document.</summary>
    public bool IsMetadataDocument { get; set; }

    public DateTimeOffset RegisteredAt { get; set; }

    /// <summary>When the metadata document was last read; null for a registered client.</summary>
    public DateTimeOffset? FetchedAt { get; set; }

    /// <summary>When a workspace admin blocked the client for everyone; null while it is not blocked.</summary>
    public DateTimeOffset? BlockedAt { get; set; }

    /// <summary>The websites and address schemes of its own that a blocked client was seen at: those of its metadata document and of the addresses its connections returned to.</summary>
    public string[] BlockedHosts { get; set; } = [];

    /// <summary>The host of the metadata document's address; null for a registered client.</summary>
    public string? Host => IsMetadataDocument && Uri.TryCreate(ClientId, UriKind.Absolute, out Uri? address) ? address.Authority : null;

    /// <summary>The letters and digits of the name, case aside; empty when the name is only the place of a return address.</summary>
    private string NameKey => ReturnAddresses.Any(address => RedirectAddress.PlaceOf(address) == Name) ? string.Empty : new string(Name.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Whether the client may have a person sent back to <paramref name="address" />.</summary>
    public bool AllowsRedirect(string address) => ReturnAddresses.Any(registered => RedirectAddress.Matches(registered, address));

    /// <summary>Blocks the client at <paramref name="now" />, whose connections returned to <paramref name="usedAddresses" />.</summary>
    public void Block(DateTimeOffset now, IEnumerable<string> usedAddresses)
    {
        BlockedAt ??= now;
        BlockedHosts = OwnPlacesOf(IsMetadataDocument ? usedAddresses.Append(ClientId) : usedAddresses);
    }

    /// <summary>
    ///     Whether blocking <paramref name="blocked" /> blocks this client: it has the same client id, the same name, letters
    ///     and digits only and case aside, or its metadata document or a return address is at a website or has the address scheme of the blocked one.
    /// </summary>
    public bool IsBlockedWith(AgentClient blocked) =>
        ClientId == blocked.ClientId
        || (NameKey.Length > 0 && NameKey == blocked.NameKey)
        || OwnPlacesOf(IsMetadataDocument ? ReturnAddresses.Append(ClientId) : ReturnAddresses).Intersect(blocked.BlockedHosts).Any();

    private static string[] OwnPlacesOf(IEnumerable<string> addresses) => addresses.Select(RedirectAddress.OwnPlaceOf).OfType<string>().Distinct().ToArray();
}

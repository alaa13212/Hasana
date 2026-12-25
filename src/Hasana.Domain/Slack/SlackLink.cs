using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Slack;

/// <summary>The tie between a person and their one account in the connected Slack workspace, made by signing in there.</summary>
[Index(nameof(PersonId), IsUnique = true)]
[Index(nameof(SlackUserId), IsUnique = true)]
public sealed class SlackLink
{
    private const int MAX_USER_ID_LENGTH = 50;

    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>Slack's id of the account.</summary>
    [StringLength(MAX_USER_ID_LENGTH)] public string SlackUserId { get; set; } = string.Empty;

    /// <summary>Whether Slack came to refuse messages to the account.</summary>
    public bool IsRefused { get; set; }

    /// <summary>When the next message may be sent; null before the first.</summary>
    public DateTimeOffset? NextMessageAt { get; set; }

    public Person Person { get; set; } = null!;
}

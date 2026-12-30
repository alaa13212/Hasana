using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Slack;

/// <summary>What a workspace admin said of whose an account in the connected Slack workspace is, for Daily checks only; no message goes through it.</summary>
[Index(nameof(PersonId), IsUnique = true)]
[Index(nameof(SlackUserId), IsUnique = true)]
public sealed class SlackTie
{
    public const int MAX_NAME_LENGTH = 200;

    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>Slack's id of the account.</summary>
    [StringLength(SlackLink.MAX_USER_ID_LENGTH)] public string SlackUserId { get; set; } = string.Empty;

    /// <summary>The name Slack showed for the account when the tie was made.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string AccountName { get; set; } = string.Empty;

    public Person Person { get; set; } = null!;
}

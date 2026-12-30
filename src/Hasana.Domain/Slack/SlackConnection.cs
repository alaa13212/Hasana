using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Slack;

/// <summary>The organisation's connection to one Slack workspace; one row at most.</summary>
public sealed class SlackConnection
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    public const int MAX_CLIENT_ID_LENGTH = 100;

    private const int MAX_WORKSPACE_ID_LENGTH = 50;

    private const int MAX_WORKSPACE_NAME_LENGTH = 500;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    /// <summary>Slack's id of the workspace.</summary>
    [StringLength(MAX_WORKSPACE_ID_LENGTH)] public string WorkspaceId { get; set; } = string.Empty;

    /// <summary>The workspace's name when the keys were saved.</summary>
    [StringLength(MAX_WORKSPACE_NAME_LENGTH)] public string WorkspaceName { get; set; } = string.Empty;

    /// <summary>The bot token messages are sent with, encrypted at rest.</summary>
    public string EncryptedToken { get; set; } = string.Empty;

    [StringLength(MAX_CLIENT_ID_LENGTH)] public string ClientId { get; set; } = string.Empty;

    /// <summary>The secret people are signed in with, encrypted at rest.</summary>
    public string EncryptedClientSecret { get; set; } = string.Empty;

    /// <summary>Why nothing is sent; null while Slack takes messages.</summary>
    public SlackProblem? Problem { get; set; }

    /// <summary>Until when Slack asked for no message; null when it did not.</summary>
    public DateTimeOffset? PausedUntil { get; set; }

    /// <summary>Whether Daily checks are on, for which the app needs more permissions.</summary>
    public bool HasDailyChecks { get; set; }
}

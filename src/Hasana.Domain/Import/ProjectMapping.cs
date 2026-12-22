using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Import;

/// <summary>The row that maps a crawled Asana project to a Hasana team and a kind of project, which the team's lead signs off.</summary>
public sealed class ProjectMapping
{
    /// <summary>The longest note a signer sends a row back with.</summary>
    public const int MAX_NOTE_LENGTH = 1000;

    [Key, ForeignKey(nameof(Project))] public long ProjectId { get; set; }

    /// <summary>The name of the Asana team the project belongs to; null when it belongs to none.</summary>
    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string? AsanaTeamName { get; set; }

    /// <summary>The id of the Hasana team the project goes to; null until one is chosen.</summary>
    public long? TeamId { get; set; }

    /// <summary>The kind of project the project arrives as.</summary>
    public ProjectKind Kind { get; set; }

    public MappingSignOff SignOff { get; set; }

    /// <summary>The id of the person who signed the row off or sent it back; null while it awaits.</summary>
    public long? DecidedById { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    [StringLength(MAX_NOTE_LENGTH)] public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public AsanaProject Project { get; set; } = null!;

    public Team? Team { get; set; }

    public Person? DecidedBy { get; set; }

    /// <summary>Sends the project to the team with <paramref name="teamId" />; a different team clears the sign-off and any note.</summary>
    public void ChangeTeam(long teamId)
    {
        if (TeamId == teamId)
            return;

        TeamId = teamId;
        ClearSignOff();
    }

    /// <summary>Has the project arrive as <paramref name="kind" />; a different kind clears the sign-off and any note unless <paramref name="isBySigner" />, the person changing it being one who signs the row.</summary>
    public void ChangeKind(ProjectKind kind, bool isBySigner)
    {
        if (Kind == kind)
            return;

        Kind = kind;
        if (!isBySigner)
            ClearSignOff();
    }

    /// <summary>Signs the row off.</summary>
    public void Approve(MappingDecision decision)
    {
        Decide(MappingSignOff.SignedOff, decision);
        Note = null;
    }

    /// <summary>Sends the row back with <paramref name="note" />.</summary>
    public void SendBack(MappingDecision decision, string note)
    {
        Decide(MappingSignOff.SentBack, decision);
        Note = note.Trim();
    }

    private void ClearSignOff()
    {
        SignOff = MappingSignOff.Awaiting;
        DecidedById = null;
        DecidedAt = null;
        Note = null;
    }

    private void Decide(MappingSignOff signOff, MappingDecision decision)
    {
        SignOff = signOff;
        DecidedById = decision.PersonId;
        DecidedAt = decision.At;
    }
}

using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A user of the picked Asana workspace and how the import brings them in.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaUser
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email Asana gives, normalised; null when it gives none.</summary>
    public string? Email { get; set; }

    /// <summary>Whether the user's membership of the Asana workspace is active.</summary>
    public bool IsActive { get; set; }

    public bool IsGuest { get; set; }

    public PersonArrival Arrival { get; set; }

    /// <summary>Whether the arrival is fixed: a user with no email arrives deactivated, by name only.</summary>
    public bool IsArrivalFixed => Email is null;

    /// <summary>The arrival a user starts with: members await sign-in or an invite, guests, leavers and users with no email arrive deactivated.</summary>
    public static PersonArrival ArrivalOf(AsanaUserFacts facts)
    {
        if (facts.Email is null || facts.IsGuest || !facts.IsActive)
            return PersonArrival.Deactivated;

        return facts.CanSignIn ? PersonArrival.AwaitsSignIn : PersonArrival.AwaitsInvite;
    }
}

/// <summary>What Asana says of a user, and whether the workspace has a sign-in provider the user could use.</summary>
public readonly record struct AsanaUserFacts(string? Email, bool IsGuest, bool IsActive, bool CanSignIn);

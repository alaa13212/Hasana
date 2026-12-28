using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Import;

/// <summary>A user of the picked Asana workspace and how the import brings them in.</summary>
[Index(nameof(Gid), IsUnique = true)]
public sealed class AsanaUser
{
    public long Id { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string Gid { get; set; } = string.Empty;

    [StringLength(AsanaImport.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email the user joins or arrives as a person by, normalised: the latest one a crawl gave, or an earlier one a person in Hasana has; null when there is none.</summary>
    public string? Email { get; set; }

    /// <summary>The id of the person the user joined or arrived as, whatever email either has now; null until a crawl or load finds or makes one by <see cref="Email" />.</summary>
    public long? PersonId { get; set; }

    public Person? Person { get; set; }

    /// <summary>The hash of the user's photo last given to the person they are; null until one is.</summary>
    [StringLength(TokenHashes.LENGTH)] public string? PhotoHash { get; set; }

    /// <summary>Whether the user's membership of the Asana workspace is active; null when the latest crawl was not told.</summary>
    public bool? IsActive { get; set; }

    /// <summary>Whether the user is a guest of the Asana workspace; null when the latest crawl was not told.</summary>
    public bool? IsGuest { get; set; }

    /// <summary>Whether Asana does not say if the user is a member, while it never called them a guest or inactive.</summary>
    public bool IsMembershipUnknown => IsGuest != true && IsActive != false && (IsGuest is null || IsActive is null);

    public PersonArrival Arrival { get; set; }

    /// <summary>Whether a workspace admin chose <see cref="Arrival" />.</summary>
    public bool IsArrivalChosen { get; set; }

    /// <summary>Whether the arrival is fixed: a user with no email arrives deactivated, by name only.</summary>
    public bool IsArrivalFixed => Email is null;

    /// <summary>The arrival a user starts with: members await sign-in or an invite; guests, leavers, users with no email and users whose membership Asana does not tell arrive deactivated.</summary>
    public static PersonArrival ArrivalOf(AsanaUserFacts facts)
    {
        if (facts.Email is null || facts.IsGuest != false || facts.IsActive != true)
            return PersonArrival.Deactivated;

        return facts.CanSignIn ? PersonArrival.AwaitsSignIn : PersonArrival.AwaitsInvite;
    }

    /// <summary>Has the user arrive as a workspace admin chose.</summary>
    public void ChooseArrival(PersonArrival arrival)
    {
        Arrival = arrival;
        IsArrivalChosen = true;
    }

    /// <summary>
    ///     Takes what a crawl says of the user, a guest or inactive one staying so while it does not say, and works out the arrival again unless an admin chose it. A choice to arrive active ends when
    ///     the user turns out to have left Asana or to be a guest, or has no email any more.
    /// </summary>
    public void Follow(AsanaUserFacts facts)
    {
        bool hasLeft = IsActive != false && facts.IsActive == false;
        bool isNewlyGuest = IsGuest != true && facts.IsGuest == true;
        AsanaUserFacts now = facts with { IsGuest = facts.IsGuest ?? (IsGuest == true ? true : null), IsActive = facts.IsActive ?? (IsActive == false ? false : null) };
        (Email, IsGuest, IsActive) = (now.Email, now.IsGuest, now.IsActive);
        if (IsArrivalChosen && (Arrival == PersonArrival.Deactivated || (!hasLeft && !isNewlyGuest && !IsArrivalFixed)))
            return;

        IsArrivalChosen = false;
        Arrival = ArrivalOf(now);
    }
}

/// <summary>What Asana says of a user, null where it does not say, and whether the workspace has a sign-in provider the user could use.</summary>
public readonly record struct AsanaUserFacts(string? Email, bool? IsGuest, bool? IsActive, bool CanSignIn);

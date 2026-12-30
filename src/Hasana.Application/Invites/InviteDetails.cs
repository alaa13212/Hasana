using Hasana.Domain.Invites;

namespace Hasana.Application.Invites;

/// <summary>What the invite page shows whoever opens it: whose workspace the invited person joins, and as whom.</summary>
/// <param name="IsForCaller">Whether the invited person is the one signed in here.</param>
public sealed record InviteDetails(string OrganisationName, string Name, string Email, bool IsForCaller)
{
    /// <summary><paramref name="invite" /> as <paramref name="opening" /> opens it.</summary>
    public static InviteDetails From(Invite invite, InviteOpening opening) => new(opening.OrganisationName, invite.Person.Name, invite.Person.Email, invite.PersonId == opening.CallerId);
}

/// <summary>Where an invite is opened: the name of the organisation and the id of the person signed in, null for nobody.</summary>
public readonly record struct InviteOpening(string OrganisationName, long? CallerId);

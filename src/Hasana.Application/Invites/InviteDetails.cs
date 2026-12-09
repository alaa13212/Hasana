namespace Hasana.Application.Invites;

/// <summary>What the invite page shows the invited person: whose workspace they join, and as whom.</summary>
public sealed record InviteDetails(string OrganisationName, string Name, string Email);

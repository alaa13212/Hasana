namespace Hasana.Domain.Import;

/// <summary>How an Asana user arrives in Hasana as a new person.</summary>
public enum PersonArrival
{
    /// <summary>Active, and signs in through the workspace's sign-in provider.</summary>
    AwaitsSignIn,

    /// <summary>Active, and is invited by email once the bulk import is done.</summary>
    AwaitsInvite,

    Deactivated,
}

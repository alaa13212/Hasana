using Hasana.Domain.People;

namespace Hasana.Application.SignIn;

/// <summary>The person a session belongs to.</summary>
public sealed record SignedInPerson(long Id, string Name, bool IsWorkspaceAdmin, bool HasLetterShortcuts)
{
    /// <summary>The signed-in view of a person.</summary>
    public static SignedInPerson From(Person person) => new(person.Id, person.Name, person is { IsWorkspaceAdmin: true, IsDeactivated: false }, person.HasLetterShortcuts);
}

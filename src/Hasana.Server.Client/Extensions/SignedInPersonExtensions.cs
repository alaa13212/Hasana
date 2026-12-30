using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Client.Extensions;

public static class SignedInPersonExtensions
{
    /// <summary>Whether <paramref name="person" /> is a workspace admin, as far as Hasana last answered; <paramref name="refused" /> is what it last refused, null for nothing.</summary>
    public static bool IsStillWorkspaceAdmin(this SignedInPerson person, Refusal? refused) => person.IsWorkspaceAdmin && refused != Refusal.NotWorkspaceAdmin;
}

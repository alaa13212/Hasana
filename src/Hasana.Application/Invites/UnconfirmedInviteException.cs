using Hasana.Application.People;
using Hasana.Application.Refusals;

namespace Hasana.Application.Invites;

/// <summary>An invite refused until the workspace admin confirms that it is for <paramref name="holder" />, who has its email and an account at the sign-in provider.</summary>
public sealed class UnconfirmedInviteException(PersonSummary holder) : RefusedException(Refusal.InviteNotConfirmed)
{
    public PersonSummary Holder { get; } = holder;
}

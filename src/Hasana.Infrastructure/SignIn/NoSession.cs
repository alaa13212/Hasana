using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.SignIn;

/// <summary>The session outside any browser request, such as in a background job: nobody's, and none can start.</summary>
internal sealed class NoSession : ICurrentSession
{
    public long? PersonId => null;

    public bool IsAgent => false;

    public Task<SessionSignIn> GetSignInAsync() => throw new InvalidOperationException("There is no session outside a browser request.");

    public Task StartAsync(SignedInPerson person, SessionSignIn signIn) =>
        throw new InvalidOperationException($"Cannot start a session for PersonId={person.Id} outside a browser request.");

    public Task ContinueAsync(int version) => throw new InvalidOperationException("There is no session to go on with outside a browser request.");

    public Task EndAsync() => Task.CompletedTask;
}

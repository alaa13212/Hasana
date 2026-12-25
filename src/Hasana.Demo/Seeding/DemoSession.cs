using Hasana.Application.SignIn;
using Hasana.Domain.SignIn;

namespace Hasana.Demo.Seeding;

/// <summary>The session of the person whom the seeding acts for.</summary>
internal sealed class DemoSession(DemoActor actor) : ICurrentSession
{
    public long? PersonId => actor.PersonId;

    public bool IsAgent => false;

    public Task<SessionSignIn> GetSignInAsync() => Task.FromResult(new SessionSignIn(SignInMethod.Password, 0));

    public Task StartAsync(SignedInPerson person, SessionSignIn signIn) => Task.CompletedTask;

    public Task ContinueAsync(int version) => Task.CompletedTask;

    public Task EndAsync() => Task.CompletedTask;
}

/// <summary>Whom the seeding acts for now; nobody while jobs run.</summary>
internal sealed class DemoActor
{
    public long? PersonId { get; set; }
}

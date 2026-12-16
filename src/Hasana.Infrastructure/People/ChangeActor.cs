using Hasana.Application.SignIn;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.People;

internal sealed class ChangeActor(ICurrentSession session) : IChangeActor
{
    private long? _authorId;

    public long? PersonId => _authorId ?? session.PersonId;

    public bool IsAgent => _authorId is null && session.IsAgent;

    public bool IsGitHub => _authorId is not null;

    public long RequirePersonId() => _authorId ?? session.RequirePersonId();

    public void ActForGitHub(long authorId) => _authorId = authorId;
}

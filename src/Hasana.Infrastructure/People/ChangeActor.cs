using Hasana.Application.SignIn;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.People;

internal sealed class ChangeActor(ICurrentSession session) : IChangeActor
{
    private long? _actorId;
    private bool _isGitHub;

    public long? PersonId => _actorId ?? session.PersonId;

    public bool IsAgent => _actorId is null && session.IsAgent;

    public bool IsGitHub => _isGitHub;

    public long RequirePersonId() => _actorId ?? session.RequirePersonId();

    public void ActForGitHub(long authorId)
    {
        _actorId = authorId;
        _isGitHub = true;
    }

    public void RecordAs(long personId) => _actorId = personId;
}

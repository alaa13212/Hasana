using Hasana.Application.Invites;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IInviteService" /> whose answers the test sets and whose calls it records.</summary>
internal sealed class StubInviteService : IInviteService
{
    public const string TOKEN = "secret-token";

    public static readonly InviteDetails DETAILS = new("استوديو النور", "عمر حداد", "omar@alnoor.example");

    public List<WaitingInvite> Waiting { get; } = new();

    /// <summary>What listing refuses with, or null to list <see cref="Waiting" />.</summary>
    public Refusal? ListRefusal { get; set; }

    /// <summary>What resending refuses with, or null to resend.</summary>
    public Refusal? ResendRefusal { get; set; }

    /// <summary>What opening and accepting the invite refuse with, or null to let them through.</summary>
    public Refusal? LinkRefusal { get; set; }

    public bool IsEmailed { get; set; }

    public List<InviteForm> Invites { get; } = new();

    public List<long> Resends { get; } = new();

    public List<AcceptInviteForm> Accepts { get; } = new();

    public Task<IReadOnlyList<WaitingInvite>> ListAsync(CancellationToken cancellationToken) =>
        ListRefusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult<IReadOnlyList<WaitingInvite>>(Waiting.ToList());

    public Task<SentInvite> InviteAsync(InviteForm form, CancellationToken cancellationToken)
    {
        Invites.Add(new InviteForm { Name = form.Name, Email = form.Email });
        return Task.FromResult(new SentInvite(Invites.Count, TOKEN, IsEmailed));
    }

    public Task<SentInvite> ResendAsync(long inviteId, CancellationToken cancellationToken)
    {
        if (ResendRefusal is { } refusal)
            throw new RefusedException(refusal);

        Resends.Add(inviteId);
        return Task.FromResult(new SentInvite(inviteId, TOKEN, IsEmailed));
    }

    public Task<InviteDetails> OpenAsync(string token, CancellationToken cancellationToken) =>
        LinkRefusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(DETAILS);

    public Task AcceptAsync(AcceptInviteForm form, CancellationToken cancellationToken)
    {
        Accepts.Add(form);
        return LinkRefusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }
}

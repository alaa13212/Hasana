using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.DailyChecks;

/// <summary>The ties of Slack accounts to people who did not link Slack, by which Daily checks recognise them; for workspace admins only.</summary>
[RemoteService]
public interface ISlackTieService
{
    /// <summary>Every tie, by the name of its person.</summary>
    Task<IReadOnlyList<SlackTieView>> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Asks Slack who in the channels of the Daily checks Hasana does not recognise, each with the person to suggest. Refuses with <see cref="Refusal.SlackNotConnected" />,
    ///     <see cref="Refusal.DailyChecksOff" />, <see cref="Refusal.SlackNotWorking" />, <see cref="Refusal.SlackUnreachable" />, <see cref="Refusal.SlackPermissionMissing" />
    ///     or <see cref="Refusal.SlackRequestRefused" />.
    /// </summary>
    Task<UnrecognisedSlackAccounts> FindUnrecognisedAsync(CancellationToken cancellationToken);

    /// <summary>The active people without a Slack link or a tie, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> GetPeopleToTieAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Ties an account to a person and gives every tie. Refuses as <see cref="FindUnrecognisedAsync" /> does, with <see cref="Refusal.UnknownSlackAccount" /> an account Slack does not know or no person uses,
    ///     with <see cref="Refusal.UnknownPerson" /> one who is not active, with <see cref="Refusal.SlackAccountTaken" /> an account another person has and with
    ///     <see cref="Refusal.PersonHasSlackAccount" /> a person who has one.
    /// </summary>
    Task<IReadOnlyList<SlackTieView>> TieAsync(SlackTieForm form, CancellationToken cancellationToken);

    /// <summary>Makes the suggested ties of <paramref name="suggestions" /> that still hold. Refuses as <see cref="FindUnrecognisedAsync" /> does.</summary>
    Task<AcceptedSlackTies> AcceptAsync(IReadOnlyList<SlackTieForm> suggestions, CancellationToken cancellationToken);

    /// <summary>Removes a tie and gives those left. Refuses with <see cref="Refusal.UnknownSlackTie" />.</summary>
    Task<IReadOnlyList<SlackTieView>> RemoveAsync(long tieId, CancellationToken cancellationToken);
}

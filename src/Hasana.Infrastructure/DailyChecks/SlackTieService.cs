using Hasana.Application.DailyChecks;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class SlackTieService(HasanaDbContext db, ISlackDirectory directory, IDailyCheckConnection slack, ICurrentPerson currentPerson, IChangeList changes) : ISlackTieService
{
    public async Task<IReadOnlyList<SlackTieView>> GetAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await ReadAsync(cancellationToken);
    }

    public async Task<UnrecognisedSlackAccounts> FindUnrecognisedAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SlackConnection connection = await slack.GetOnConnectionAsync(cancellationToken);
        string token = await slack.OpenTokenAsync(connection, cancellationToken);
        HashSet<string> memberIds = [];
        List<string> unreadChannels = [];
        foreach (var channel in await db.DailyChecks.OrderBy(check => check.ChannelName).ThenBy(check => check.Id).Select(check => new { check.ChannelId, check.ChannelName }).ToListAsync(cancellationToken))
        {
            SlackFinding<IReadOnlyList<string>> members = await directory.ReadMembersAsync(token, channel.ChannelId, cancellationToken);
            if (members.Found is { } found)
                memberIds.UnionWith(found);
            else if (members.Error is { } error && SlackErrors.FindTokenProblem(error) is null)
                unreadChannels.Add(channel.ChannelName);
            else
                throw await slack.RefusalOfAsync(connection, members.Error, cancellationToken);
        }

        string[] askedIds = memberIds.ToArray();
        memberIds.ExceptWith(await db.RecognisedSlackAccounts().Where(account => askedIds.Contains(account.SlackUserId)).Select(account => account.SlackUserId).ToListAsync(cancellationToken));
        IReadOnlyList<SlackAccount> accounts = await ReadAccountsAsync(new OpenConnection(connection, token), memberIds, cancellationToken);
        IReadOnlyDictionary<string, Person> suggested = await SuggestAsync(accounts, cancellationToken);
        return new UnrecognisedSlackAccounts(accounts.OrderBy(account => account.ShownName, StringComparer.CurrentCultureIgnoreCase).ThenBy(account => account.Id, StringComparer.Ordinal)
            .Select(account => new UnrecognisedSlackAccount(account.Id, account.ShownName, suggested.TryGetValue(account.Id, out Person? person) ? PersonSummary.Named(person.Id, person.Name) : null)).ToList(), unreadChannels);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetPeopleToTieAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return PersonSummary.ByName(await PeopleToTie().ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<SlackTieView>> TieAsync(SlackTieForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        SlackConnection asked = await slack.GetOnConnectionAsync(cancellationToken);
        SlackFinding<SlackAccount> answer = await directory.ReadAccountAsync(await slack.OpenTokenAsync(asked, cancellationToken), form.AccountId, cancellationToken);
        if (answer.Found is not { } account)
            throw await slack.RefusalOfAsync(asked, answer.Error, cancellationToken);
        if (!account.IsPersons)
            throw new RefusedException(Refusal.UnknownSlackAccount);

        await db.ChangeHoldingSlackAsync(async () =>
        {
            await RequireSameWorkspaceAsync(asked, cancellationToken);
            await db.HoldPeopleForAsync(admin.Id, [form.PersonId], cancellationToken);
            Person person = await db.People.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == form.PersonId && candidate.DeactivatedAt == null, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownPerson);
            if (await db.RecognisedSlackAccounts().AnyAsync(known => known.SlackUserId == account.Id && known.PersonId != person.Id, cancellationToken))
                throw new RefusedException(Refusal.SlackAccountTaken);
            if (await db.RecognisedSlackAccounts().AnyAsync(known => known.PersonId == person.Id, cancellationToken))
                throw new RefusedException(Refusal.PersonHasSlackAccount);

            Add(admin, new NewTie(person, account));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ReadAsync(cancellationToken);
    }

    public async Task<AcceptedSlackTies> AcceptAsync(IReadOnlyList<SlackTieForm> suggestions, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        foreach (SlackTieForm suggestion in suggestions)
            RefusalRules.Enforce(suggestion);

        SlackConnection asked = await slack.GetOnConnectionAsync(cancellationToken);
        OpenConnection open = new(asked, await slack.OpenTokenAsync(asked, cancellationToken));
        IReadOnlyList<SlackAccount> accounts = await ReadAccountsAsync(open, suggestions.Select(suggestion => suggestion.AccountId).ToHashSet(), cancellationToken);
        long[] personIds = suggestions.Select(suggestion => suggestion.PersonId).Distinct().ToArray();
        HashSet<string> tied = [];
        await db.ChangeHoldingSlackAsync(async () =>
        {
            tied.Clear();
            await RequireSameWorkspaceAsync(asked, cancellationToken);
            await db.HoldPeopleForAsync(admin.Id, personIds, cancellationToken);
            IReadOnlyDictionary<string, Person> suggested = await SuggestAsync(accounts, cancellationToken);
            foreach (SlackAccount account in accounts)
            {
                if (!suggested.TryGetValue(account.Id, out Person? person) || !suggestions.Any(suggestion => suggestion.AccountId == account.Id && suggestion.PersonId == person.Id))
                    continue;

                Add(admin, new NewTie(person, account));
                tied.Add(account.Id);
            }

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return new AcceptedSlackTies(await ReadAsync(cancellationToken), suggestions.Select(suggestion => suggestion.AccountId).Where(accountId => !tied.Contains(accountId)).Distinct().ToList());
    }

    public async Task<IReadOnlyList<SlackTieView>> RemoveAsync(long tieId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingSlackAsync(async () =>
        {
            SlackTie tie = await db.SlackTies.Include(item => item.Person).SingleOrDefaultAsync(item => item.Id == tieId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownSlackTie);
            db.SlackTies.Remove(tie);
            changes.Add(admin, OrganisationSettingChange.OfSlackTie(new RecordedSlackTieChange(tie.Person.Name, tie.AccountName, IsMade: false)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ReadAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<SlackTieView>> ReadAsync(CancellationToken cancellationToken) =>
        (await db.SlackTies.AsNoTracking().Include(tie => tie.Person).OrderBy(tie => tie.Person.Name).ThenBy(tie => tie.Id).ToListAsync(cancellationToken)).Select(SlackTieView.From).ToList();

    /// <summary>The people among the accounts with <paramref name="accountIds" />, as Slack describes them; refuses when it does not answer or refuses.</summary>
    private async Task<IReadOnlyList<SlackAccount>> ReadAccountsAsync(OpenConnection open, IReadOnlySet<string> accountIds, CancellationToken cancellationToken)
    {
        SlackFinding<IReadOnlyList<SlackAccount>> accounts = await directory.ReadAccountsAsync(open.Token, accountIds, cancellationToken);
        return accounts.Found ?? throw await slack.RefusalOfAsync(open.Connection, accounts.Error, cancellationToken);
    }

    /// <summary>The active people without a Slack link or a tie.</summary>
    private IQueryable<Person> PeopleToTie() =>
        db.People.AsNoTracking().Where(person => person.DeactivatedAt == null && !db.RecognisedSlackAccounts().Any(account => account.PersonId == person.Id));

    /// <summary>Whom to suggest for each of <paramref name="accounts" />, by Slack's id: the person to tie whose email it alone has, unless the account has a person already.</summary>
    private async Task<IReadOnlyDictionary<string, Person>> SuggestAsync(IReadOnlyList<SlackAccount> accounts, CancellationToken cancellationToken)
    {
        string[] accountIds = accounts.Select(account => account.Id).ToArray();
        List<string> recognised = await db.RecognisedSlackAccounts().Where(account => accountIds.Contains(account.SlackUserId)).Select(account => account.SlackUserId).ToListAsync(cancellationToken);
        Dictionary<string, string> accountOf = accounts.Where(account => !string.IsNullOrWhiteSpace(account.Profile?.Email)).GroupBy(account => EmailAddress.Normalise(account.Profile!.Email!))
            .Where(sharing => sharing.Count() == 1 && !recognised.Contains(sharing.Single().Id)).ToDictionary(sharing => sharing.Key, sharing => sharing.Single().Id);
        string[] emails = accountOf.Keys.ToArray();
        return (await PeopleToTie().Where(person => emails.Contains(person.Email)).ToListAsync(cancellationToken)).ToDictionary(person => accountOf[person.Email]);
    }

    /// <summary>Refuses when the connection is no longer to the Slack workspace of <paramref name="asked" />, or cannot be used.</summary>
    private async Task RequireSameWorkspaceAsync(SlackConnection asked, CancellationToken cancellationToken)
    {
        if ((await slack.GetOnConnectionAsync(cancellationToken)).WorkspaceId != asked.WorkspaceId)
            throw new RefusedException(Refusal.UnknownSlackAccount);
    }

    /// <summary>Makes <paramref name="tie" />, unsaved, and records it in the change list.</summary>
    private void Add(Person admin, NewTie tie)
    {
        (Person person, SlackAccount account) = tie;
        string name = account.ShownName.CutTo(SlackTie.MAX_NAME_LENGTH);
        db.SlackTies.Add(new SlackTie { PersonId = person.Id, SlackUserId = account.Id, AccountName = name });
        changes.Add(admin, OrganisationSettingChange.OfSlackTie(new RecordedSlackTieChange(person.Name, name, IsMade: true)));
    }

    /// <summary>An account to be tied to a person.</summary>
    private readonly record struct NewTie(Person Person, SlackAccount Account);

    /// <summary>A connection to Slack and its bot token.</summary>
    private readonly record struct OpenConnection(SlackConnection Connection, string Token);
}

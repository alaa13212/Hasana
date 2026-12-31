using Hasana.Application.Refusals;
using Hasana.Domain.DailyChecks;
using Hasana.RemoteService;

namespace Hasana.Application.DailyChecks;

/// <summary>The organisation's Daily checks; for workspace admins only.</summary>
[RemoteService]
public interface IDailyCheckService
{
    Task<DailyCheckSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Turns Daily checks on or off, which keeps every check; a check whose time has passed that day posts next on the next Working day. Refuses with <see cref="Refusal.SlackNotConnected" />.
    /// </summary>
    Task<DailyCheckSettings> TurnAsync(bool isOn, CancellationToken cancellationToken);

    /// <summary>
    ///     Asks Slack which of <see cref="SlackPermissions.FOR_DAILY_CHECKS" /> the connected app lacks. Refuses with <see cref="Refusal.SlackNotConnected" />, <see cref="Refusal.SlackNotWorking" />
    ///     or <see cref="Refusal.SlackUnreachable" />.
    /// </summary>
    Task<IReadOnlyList<string>> FindMissingPermissionsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The channels Slack shows the app, by name. Refuses as <see cref="FindMissingPermissionsAsync" /> does, and with <see cref="Refusal.DailyChecksOff" />, <see cref="Refusal.SlackPermissionMissing" />
    ///     or <see cref="Refusal.SlackRequestRefused" />.
    /// </summary>
    Task<IReadOnlyList<SlackChannel>> GetChannelsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     The people in the channel of a check, by the names its report gives them. Refuses as <see cref="GetChannelsAsync" /> does, with <see cref="Refusal.UnknownDailyCheck" />, and with
    ///     <see cref="Refusal.UnknownSlackChannel" /> when Slack does not show the app the channel.
    /// </summary>
    Task<IReadOnlyList<ChannelMember>> GetMembersAsync(long checkId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a check, whose first report comes on the next Working day when its time has passed today. Refuses as <see cref="GetChannelsAsync" /> does, with <see cref="Refusal.UnknownSlackChannel" />
    ///     a channel Slack does not show the app, and with <see cref="Refusal.DailyCheckChannelTaken" /> one that has a check.
    ///     Looks whether the check could post, as <see cref="ChangeAsync" /> does.
    /// </summary>
    Task<DailyCheckSettings> MakeAsync(NewDailyCheckForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes the settings of a check that differ from those the admin read. Refuses with <see cref="Refusal.UnknownDailyCheck" />, <see cref="Refusal.DailyCheckChangedMeanwhile" /> for a setting somebody else changed since, except the reasons to mention people, of which those that each turned on or off all count, <see cref="Refusal.SkipDatePassed" /> for a new Skip date before today, and someone newly left out as <see cref="GetMembersAsync" /> does or with <see cref="Refusal.UnknownChannelMember" />. A time still ahead today brings today's report unless that is settled already; one that has passed counts from the next Working day, also when today stops being a Skip date.
    ///     Then looks whether the check could post, without posting, even when no setting differs: the settings answered tell what keeps it from running, or that nothing does any more; a problem whose end the look cannot tell stays.
    /// </summary>
    Task<DailyCheckSettings> ChangeAsync(DailyCheckForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a check. Refuses with <see cref="Refusal.UnknownDailyCheck" />.</summary>
    Task<DailyCheckSettings> DeleteAsync(long checkId, CancellationToken cancellationToken);
}

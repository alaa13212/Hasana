using System.Buffers.Text;
using Hasana.Application.Agents;
using Hasana.Application.Push;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

internal sealed class PushDeviceService(HasanaDbContext db, IChangeActor actor, ICurrentSession session, ICurrentBrowser browser, IPushKeys keys, PushHosts hosts, IConfiguredAddress address, TimeProvider clock) : IPushDeviceService
{
    private const int SECRET_BYTES = 16;

    public async Task<PushSetup> GetAsync(CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        Guid? here = browser.Key;
        PushDeviceReadout readout = new(here, clock.GetUtcNow());
        List<PushDevice> devices = await db.PushDevices.AsNoTracking().Where(device => device.PersonId == me)
            .OrderByDescending(device => device.LastUsedAt).ThenByDescending(device => device.Id).ToListAsync(cancellationToken);
        return new PushSetup(await FindPublicKeyAsync(cancellationToken), devices.Any(device => device.BrowserKey == here),
            devices.Select(device => PushDeviceView.From(device, readout)).ToList())
        {
            IsOffForEveryone = !await IsPushOnAsync(cancellationToken),
        };
    }

    public async Task TurnOnAsync(PushDeviceForm form, CancellationToken cancellationToken)
    {
        Check(form);
        if (await FindPublicKeyAsync(cancellationToken) is null)
            throw new RefusedException(Refusal.PushNotSetUp);
        if (!await IsPushOnAsync(cancellationToken))
            throw new RefusedException(Refusal.PushTurnedOff);

        await ChangeHereAsync(form, (device, me) =>
        {
            if (device is not null)
                return device;

            PushDevice added = new() { PersonId = me };
            db.PushDevices.Add(added);
            return added;
        }, cancellationToken);
    }

    public async Task<bool> RenewAsync(PushDeviceForm form, CancellationToken cancellationToken)
    {
        Check(form);
        return await ChangeHereAsync(form, (device, _) => device, cancellationToken);
    }

    public async Task RemoveAsync(long deviceId, CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        if (await db.PushDevices.Where(device => device.Id == deviceId && device.PersonId == me).ExecuteDeleteAsync(cancellationToken) == 0)
            throw new RefusedException(Refusal.UnknownPushDevice);
    }

    private Task<bool> IsPushOnAsync(CancellationToken cancellationToken) => db.Organisations.AnyAsync(organisation => organisation.IsPushOn, cancellationToken);

    /// <summary>The public key browsers turn push on with; null when the install has no https address or no secret key.</summary>
    private async Task<string?> FindPublicKeyAsync(CancellationToken cancellationToken) => address.FindPushContact() is null ? null : await keys.ReadPublicKeyAsync(cancellationToken);

    /// <summary>
    ///     Writes <paramref name="form" /> to the device <paramref name="choose" /> gives for the caller's own in the calling browser, null when they have none,
    ///     ends push there for anyone else, and on the caller's devices past <see cref="PushDevice.MAX_PER_PERSON" />; answers whether a device was chosen.
    /// </summary>
    private async Task<bool> ChangeHereAsync(PushDeviceForm form, Func<PushDevice?, long, PushDevice?> choose, CancellationToken cancellationToken)
    {
        long me = actor.RequirePersonId();
        Guid? key = browser.Key;
        SessionSignIn signIn = await session.GetSignInAsync();
        PushDevice? kept = null;
        await db.ChangeHoldingPersonAsync(me, async () =>
        {
            if (!await db.People.AnyAsync(person => person.Id == me && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            await db.RequireCurrentSignInAsync(me, signIn, cancellationToken);

            List<PushDevice> here = await db.PushDevices.Where(device => device.BrowserKey == key || device.Address == form.Address).ToListAsync(cancellationToken);
            kept = choose(here.Where(device => device.PersonId == me).MaxBy(device => device.BrowserKey == key), me);
            db.PushDevices.RemoveRange(here.Where(device => device != kept));
            if (kept is not null)
                Write(kept, form);

            await db.SaveChangesAsync(cancellationToken);
            if (kept is not null)
                await MakeRoomAsync(kept, cancellationToken);
        });
        return kept is not null;
    }

    /// <summary>Ends push on the devices used longest ago of the person of <paramref name="kept" />, never on it, while they have more than <see cref="PushDevice.MAX_PER_PERSON" />.</summary>
    private Task MakeRoomAsync(PushDevice kept, CancellationToken cancellationToken) =>
        db.PushDevices.Where(device => device.PersonId == kept.PersonId && device.Id != kept.Id)
            .OrderByDescending(device => device.LastUsedAt).ThenByDescending(device => device.Id).Skip(PushDevice.MAX_PER_PERSON - 1).ExecuteDeleteAsync(cancellationToken);

    private void Write(PushDevice device, PushDeviceForm form)
    {
        device.BrowserKey = browser.KeepKey();
        device.Address = form.Address;
        device.PublicKey = form.PublicKey;
        device.Secret = form.Secret;
        device.Browser = UserAgents.BrowserOf(browser.UserAgent);
        device.System = UserAgents.SystemOf(browser.UserAgent, form.HasTouch);
        device.LastUsedAt = clock.GetUtcNow();
    }

    private void Check(PushDeviceForm form)
    {
        RefusalRules.Enforce(form);
        if (!hosts.Allows(form.Address))
            throw new RefusedException(Refusal.UnknownPushService);
        if (!PushPoint.IsValid(form.PublicKey) || !Base64Url.IsValid(form.Secret) || Base64Url.DecodeFromChars(form.Secret).Length != SECRET_BYTES)
            throw new RefusedException(Refusal.InvalidPushKeys);
    }
}

using Hasana.Application.Refusals;
using Hasana.Application.Settings;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IOrganisationSettingsService" /> whose settings and change list the test sets, recording each change sent.</summary>
internal sealed class StubOrganisationSettingsService : IOrganisationSettingsService
{
    public OrganisationSettings Settings { get; set; } = new() { UploadCeilingMegabytes = 100 };

    /// <summary>The change list, newest first.</summary>
    public List<SettingChange> Changes { get; } = new();

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<OrganisationSettingsForm> Forms { get; } = new();

    public Task<OrganisationSettings> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Settings);

    public Task ChangeAsync(OrganisationSettingsForm form, CancellationToken cancellationToken)
    {
        Forms.Add(form);
        return Refusal is { } refusal ? throw new RefusedException(refusal) : Task.CompletedTask;
    }

    public Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SettingChange>>(Changes.ToList());
}

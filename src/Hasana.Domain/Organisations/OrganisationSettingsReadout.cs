namespace Hasana.Domain.Organisations;

/// <summary>What the change list needs to tell of a change of settings, beside the settings themselves.</summary>
/// <param name="UploadCeilingMegabytes">The largest file the install takes.</param>
/// <param name="TeamNames">The names of the teams chosen for the Daily routine before or after the change, deleted ones included, by their ids.</param>
public sealed record OrganisationSettingsReadout(int UploadCeilingMegabytes, IReadOnlyDictionary<long, string> TeamNames);

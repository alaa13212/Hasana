namespace Hasana.Server.Apis.Tests;

/// <summary>The team Air, beside the <see cref="ArtTeamCast" />, which <paramref name="Huda" /> leads and <paramref name="Rami" /> works in.</summary>
internal sealed record AirTeam(long Id, TestWorkspace.Member Huda, TestWorkspace.Member Rami);

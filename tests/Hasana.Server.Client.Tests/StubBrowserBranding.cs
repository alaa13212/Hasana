using Hasana.Application.Branding;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IBrowserBranding" /> that answers the picked logo a test sets and records what the page was given.</summary>
internal sealed class StubBrowserBranding : IBrowserBranding
{
    public PickedLogo? Picked { get; set; }

    public List<OrganisationBranding> Applied { get; } = new();

    public Task<PickedLogo?> ReadLogoAsync(ElementReference input) => Task.FromResult(Picked);

    public Task ApplyAsync(OrganisationBranding branding)
    {
        Applied.Add(branding);
        return Task.CompletedTask;
    }
}

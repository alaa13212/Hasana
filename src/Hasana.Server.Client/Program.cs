using System.Globalization;
using Hasana.Application.DependencyInjection;
using Hasana.Server.Client;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddApplicationClient();
builder.Services.AddLocalization();

WebAssemblyHost host = builder.Build();

// Blazor starts in the browser's language; a member's pick overrides it.
string? picked = null;
try
{
    picked = await host.Services.GetRequiredService<IJSRuntime>().InvokeAsync<string?>("localStorage.getItem", Language.STORAGE_KEY);
}
catch (JSException)
{
    // Storage is blocked (private browsing): follow the browser.
}

CultureInfo culture = Language.CreateCulture(Language.Resolve(picked, CultureInfo.CurrentUICulture, Language.WORKSPACE_DEFAULT));
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

await host.RunAsync();

using Hasana.Application.DependencyInjection;
using Hasana.Server.Client;
using Hasana.Server.Client.Branding;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Reading;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
builder.RootComponents.Add<ErrorBar>("#blazor-error-ui");

builder.Services.AddScoped(services => new HttpClient(new SessionEndedHandler(services.GetRequiredService<NavigationManager>(), services.GetRequiredService<IDeviceCopies>(), services.GetRequiredService<ISigningOut>(), () => services.GetRequiredService<IDeviceStore>().ClearAsync())
{
    InnerHandler = new HeldBackHandler(services.GetRequiredService<NavigationManager>())
    {
        InnerHandler = new PageLanguageHandler { InnerHandler = new KeptAliveSaveHandler { InnerHandler = new HttpClientHandler() } },
    },
})
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
});
builder.Services.AddApplicationClient();
builder.Services.AddServerClient();
builder.Services.SoftenConnectionLosses();

WebAssemblyHost host = builder.Build();
host.Services.GetRequiredService<IFirstReads>().Offer();
IBrandingState branding = host.Services.GetRequiredService<IBrandingState>();
await branding.LoadAsync();
await host.Services.GetRequiredService<LanguageSelection>().StartAsync(branding.Current.DefaultLanguage);
await host.RunAsync();

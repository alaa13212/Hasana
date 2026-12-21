using Hasana.Application.DependencyInjection;
using Hasana.Server.Client;
using Hasana.Server.Client.Branding;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(services => new HttpClient(new SessionEndedHandler(services.GetRequiredService<NavigationManager>())
{
    InnerHandler = new PageLanguageHandler { InnerHandler = new KeptAliveSaveHandler { InnerHandler = new HttpClientHandler() } },
})
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
});
builder.Services.AddApplicationClient();
builder.Services.AddServerClient();

WebAssemblyHost host = builder.Build();
await host.Services.GetRequiredService<LanguageSelection>().StartAsync();
await host.Services.GetRequiredService<IBrandingState>().LoadAsync();
await host.RunAsync();

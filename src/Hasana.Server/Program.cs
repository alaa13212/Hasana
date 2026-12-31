using Hasana.Infrastructure.DependencyInjection;
using Hasana.Server;
using Hasana.Server.Apis.DependencyInjection;
using Hasana.Server.Apis.Extensions;
using Hasana.Server.Apis.RemoteServices;
using Hasana.Server.DependencyInjection;

if (args is [MigrateCommand.NAME, ..])
    return await MigrateCommand.RunAsync(args[1..]);
if (args is [AdminLinkCommand.NAME, ..])
    return await AdminLinkCommand.RunAsync(args[1..], new CommandContext(Console.Out, TimeProvider.System));

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
ProcessRole role = InstallConfiguration.ReadRole(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<PrepareDatabaseOnStart>();
builder.Services.AddInfrastructure(builder.Configuration, role.ShouldRunJobs);
builder.Services.AddServerApis(builder.Configuration, role.ShouldServePages);
builder.Services.AddServer();

WebApplication app = builder.Build();

if (role.ShouldServePages)
{
    app.UseTrustedProxies(app.Configuration);
    app.UseFramingProtection();
    app.UseCookiePolicy();
    app.UseResponseCompression();
    app.MapStaticAssets();
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseReadSharing();
    app.MapRemoteServices().RequireAuthorization();
    app.MapPublicApiAsNotFound();
    app.MapLiveUpdates();
    app.MapAttachments();
    app.MapRawCrawl();
    app.MapGitHubWebhooks();
    app.MapAgents();
    app.MapBrandLogos();
    app.MapPersonPictures();
    app.MapBrandedPage();
}

await app.RunAsync();
return ExitCodes.SUCCESS;

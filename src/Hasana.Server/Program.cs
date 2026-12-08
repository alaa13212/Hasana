using Hasana.Infrastructure.DependencyInjection;
using Hasana.Server;
using Hasana.Server.Apis.DependencyInjection;
using Hasana.Server.Apis.RemoteServices;

if (args is [MigrateCommand.NAME, ..])
{
    await MigrateCommand.RunAsync(args[1..]);
    return;
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
ProcessRole role = InstallConfiguration.ReadRole(builder.Configuration);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddServerApis();
builder.Services.AddHostedService<MigrateOnStart>();
if (role != ProcessRole.Web)
    builder.Services.AddJobWorker();

WebApplication app = builder.Build();

if (role != ProcessRole.Worker)
{
    app.MapStaticAssets();
    app.MapRemoteServices();
    app.MapFallbackToFile("index.html");
}

await app.RunAsync();

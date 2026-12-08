using Hasana.Infrastructure.DependencyInjection;
using Hasana.Server;
using Hasana.Server.Apis.DependencyInjection;
using Hasana.Server.Apis.RemoteServices;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddServerApis();
builder.Services.AddHostedService<MigrateOnStart>();

WebApplication app = builder.Build();

app.MapStaticAssets();
app.MapRemoteServices();
app.MapFallbackToFile("index.html");

await app.RunAsync();

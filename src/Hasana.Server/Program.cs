using Hasana.Infrastructure.Database;
using Hasana.Server;
using Hasana.Server.Apis;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<HasanaDbContext>((services, options) => options.UseNpgsql(
    services.GetRequiredService<IConfiguration>().GetConnectionString("Hasana")
    ?? throw new InvalidOperationException("Set the database connection string in ConnectionStrings__Hasana.")));
builder.Services.AddHostedService<MigrateOnStart>();

var app = builder.Build();

app.MapStaticAssets();
app.MapHasanaApi();
app.MapFallbackToFile("index.html");

await app.RunAsync();

using Hasana.Application.Setup;
using Hasana.Demo.Data;
using Hasana.Domain.Calendar;

namespace Hasana.Demo.Seeding;

/// <summary>Fills an empty database with the demo data by living through it: every change is made by Hasana's own services, as its person and at its time.</summary>
internal sealed class DemoSeeder(string connectionString, DemoData data, ILoggerFactory loggers) : IAsyncDisposable
{
    private readonly DemoStage _stage = new(connectionString, loggers);
    private readonly ILogger _logger = loggers.CreateLogger<DemoSeeder>();

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        DemoScript script = new(data, new DemoDays(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, data.TimeZone)));
        new DemoOrganisationWriter(script).Write();
        DemoTaskWriter tasks = new(script);
        foreach (DemoProject project in data.Projects)
        {
            new DemoProjectWriter(script, project).Write();
            tasks.Write(project);
        }

        tasks.WriteLinks();
        new DemoPlanWriter(script).Write();

        await _stage.PrepareAsync(cancellationToken);
        IReadOnlyList<DemoScene> scenes = script.Scenes;
        foreach (DemoScene scene in scenes)
            await _stage.PlayAsync(scene, cancellationToken);

        await _stage.ReadInboxesAsync(cancellationToken);
        _logger.LogInformation("Demo played {Count} scenes", scenes.Count);
    }

    public ValueTask DisposeAsync() => _stage.DisposeAsync();
}

using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of a project's page that saves dates by dropping what has them on a day.</summary>
public abstract class DroppingComponentBase : ActingComponentBase
{
    [Inject]
    private ILogger<DroppingComponentBase> Logger { get; set; } = null!;

    /// <summary>Runs <paramref name="save" />, which saves what was dropped in the project with <paramref name="projectId" />, and answers false when the server never took it; a refusal it keeps, as <see cref="ActingComponentBase.ActAsync" /> does.</summary>
    protected async Task<bool> TrySaveAsync(long projectId, Func<Task> save)
    {
        bool isSaved = false;
        try
        {
            await ActAsync(async () =>
            {
                await save();
                isSaved = true;
            });
            return true;
        }
        catch (Exception exception) when (!isSaved)
        {
            Logger.LogWarning(exception, "Dropped dates: saving the dates something was dropped on failed for ProjectId={ProjectId}.", projectId);
            return false;
        }
    }
}

using Hasana.Application.Projects;

namespace Hasana.Server.Client.ProjectEdits;

/// <summary>Sends a change of a project that may take people's Project role or required review, and keeps who has to be asked about first.</summary>
internal sealed class StandingLossCheck
{
    /// <summary>Everyone the change was refused over, ordered by name; empty when it was not.</summary>
    public IReadOnlyList<StandingLoss> Unconfirmed { get; private set; } = [];

    /// <summary>Runs <paramref name="send" />; false when it changed nothing, as people have to be asked about first.</summary>
    public async Task<bool> TrySendAsync(Func<Task> send)
    {
        try
        {
            await send();
            return true;
        }
        catch (UnconfirmedStandingLossException refused)
        {
            Unconfirmed = refused.Losses;
            return false;
        }
    }
}

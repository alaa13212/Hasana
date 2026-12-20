namespace Hasana.Infrastructure.Shifting;

/// <summary>Records Date changes made within the open change, so they can be undone and their notices sent.</summary>
internal interface IDateChangeRecorder
{
    /// <summary>
    ///     Saves each change with the entries it wrote, tells those concerned unless its ticket holds notices, and has it expire when its token does.
    /// </summary>
    Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken);
}

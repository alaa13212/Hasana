namespace Hasana.Infrastructure.Shifting;

/// <summary>Records Date changes made within the open change and tells those they concern.</summary>
internal interface IDateChangeRecorder
{
    /// <summary>
    ///     Records the changes of one action: tells those concerned, unless their ticket holds notices, and saves each one's Date change, if it offers Undo, with
    ///     the entries it wrote, to expire when its token does.
    /// </summary>
    Task RecordAsync(IReadOnlyList<MadeDateChange> made, CancellationToken cancellationToken);
}

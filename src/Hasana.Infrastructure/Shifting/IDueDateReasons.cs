using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Shifting;

/// <summary>The reasons people give for changing a Due date.</summary>
internal interface IDueDateReasons
{
    /// <summary>
    ///     The reason as a task's activity keeps it, from a preset of the Organisation settings and free text, either of which may be missing; null without both. Refuses with
    ///     <see cref="Refusal.UnknownDueDateReasonPreset" />.
    /// </summary>
    Task<string?> WriteAsync(string? preset, string text, CancellationToken cancellationToken);
}

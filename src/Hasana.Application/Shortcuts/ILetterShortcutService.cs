using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Shortcuts;

/// <summary>Whether the Shortcuts that are plain letters or signs, or Shift pressed twice, work for a person, on every device they sign in on.</summary>
[RemoteService]
public interface ILetterShortcutService
{
    /// <summary>Turns the signed-in person's letter Shortcuts on or off.</summary>
    [Authorize]
    Task SaveAsync(bool isOn, CancellationToken cancellationToken);
}

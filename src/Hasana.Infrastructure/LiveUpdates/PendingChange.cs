using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>One tracked entity change captured before a save so its live-update reach can be resolved once database-generated keys exist.</summary>
internal readonly record struct PendingChange(
    object Entity,
    EntityState State,
    long? OriginalTeamId = null,
    bool IsTaskVisibilityChanged = false,
    long? OriginalPersonId = null,
    bool IsClosedAtChanged = false,
    bool IsSpanChanged = false,
    bool IsDeactivationChanged = false);

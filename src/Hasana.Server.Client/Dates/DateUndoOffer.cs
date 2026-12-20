using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Dates;

/// <summary>A Date change the person just made and may still undo, with <paramref name="Kept" /> when the same change also reassigned the task, which Undo leaves.</summary>
public sealed record DateUndoOffer(string TaskName, DateChangeResult Change, KeptReassignment? Kept = null);

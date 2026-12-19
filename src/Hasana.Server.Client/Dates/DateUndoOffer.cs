using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Dates;

/// <summary>A move of a task's dates the person just made and may still undo.</summary>
public sealed record DateUndoOffer(string TaskName, DateChangeResult Change);

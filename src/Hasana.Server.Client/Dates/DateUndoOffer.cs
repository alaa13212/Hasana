using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Dates;

/// <summary>A Date change the person just made and may still undo.</summary>
public sealed record DateUndoOffer(string TaskName, DateChangeResult Change);

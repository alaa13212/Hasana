namespace Hasana.Infrastructure.Attachments;

/// <summary>Whose unsent files, and for what task.</summary>
internal readonly record struct UnsentFileHolder(long TaskId, long? PersonId);

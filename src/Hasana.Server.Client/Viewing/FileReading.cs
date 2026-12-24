namespace Hasana.Server.Client.Viewing;

/// <summary>What came of asking the server about an open file; the answer is null unless there was one.</summary>
internal readonly record struct FileReading<TAnswer>(FileReadOutcome Outcome, TAnswer? Answer = null) where TAnswer : class;

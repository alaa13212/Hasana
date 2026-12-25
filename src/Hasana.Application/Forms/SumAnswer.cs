namespace Hasana.Application.Forms;

/// <summary>The answer to a <see cref="SendingSum" />, with the seal that came with it.</summary>
public sealed record SumAnswer(string Seal, int Number);

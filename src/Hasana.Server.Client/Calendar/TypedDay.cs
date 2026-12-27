namespace Hasana.Server.Client.Calendar;

/// <summary>A day written at the end of a text, the <paramref name="Words" /> that say it and the <paramref name="Rest" /> of the text before them.</summary>
public sealed record TypedDay(DateOnly Day, string Words, string Rest);

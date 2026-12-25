namespace Hasana.Server.Client.Calendar;

/// <summary>What is wrong with a date typed.</summary>
internal enum DateFault
{
    /// <summary>The text says no day Hasana understands.</summary>
    NotUnderstood,

    /// <summary>The text says a Start date after the Due date.</summary>
    AfterDueDate,
}

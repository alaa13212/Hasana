using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;

namespace Hasana.Domain.DailyRoutines;

/// <summary>What a person wrote that they do on one day; the next day's replaces it, and nobody else reads it.</summary>
public sealed class TodaysUpdate
{
    public const int MAX_LENGTH = 10_000;

    /// <summary>How many tasks a text begins from at most.</summary>
    public const int MAX_BEGUN_TASKS = 200;

    [Key]
    public long PersonId { get; set; }

    /// <summary>The day it was written on, in the organisation's time zone.</summary>
    public DateOnly Day { get; set; }

    /// <summary>The text exactly as typed.</summary>
    [StringLength(MAX_LENGTH)] public string Text { get; set; } = string.Empty;

    [ForeignKey(nameof(PersonId))] public Person Person { get; set; } = null!;

    /// <summary>The text a person begins from: <paramref name="taskNames" />, one a line, up to the last whole one that fits.</summary>
    public static string Begin(IEnumerable<string> taskNames)
    {
        string text = string.Empty;
        foreach (string name in taskNames)
        {
            string longer = text.Length == 0 ? name : $"{text}\n{name}";
            if (longer.Length > MAX_LENGTH)
                break;

            text = longer;
        }

        return text;
    }
}

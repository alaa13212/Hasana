using System.Text.RegularExpressions;

namespace Hasana.Domain.Tasks;

/// <summary>The words in square brackets in a task's name, such as "[Bug] Confusing win state".</summary>
public static partial class BracketedWords
{
    /// <summary><paramref name="name" /> without the brackets whose words, trimmed, <paramref name="shouldTake" /> accepts, asked in their order; as it is when it accepts none.</summary>
    public static string TakeOut(string name, Func<string, bool> shouldTake)
    {
        bool isTaken = false;
        string left = Brackets().Replace(name, bracket =>
        {
            if (!shouldTake(bracket.Groups["words"].Value.Trim()))
                return bracket.Value;

            isTaken = true;
            return " ";
        });
        return isTaken ? string.Join(' ', left.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : name;
    }

    [GeneratedRegex(@"\[(?<words>[^\[\]]+)\]")]
    private static partial Regex Brackets();
}

namespace Hasana.Domain.Slack;

/// <summary>Slack's names of emoji, without the colons around them.</summary>
public static class SlackEmoji
{
    /// <summary>The emoji Slack offers for the status "Vacationing".</summary>
    public const string PALM_TREE = "palm_tree";

    /// <summary>The emoji Slack offers for the status "Out sick".</summary>
    public const string THERMOMETER_FACE = "face_with_thermometer";

    private const int MAX_NAME_LENGTH = 100;
    private const char MARK = ':';

    /// <summary>What stands between an emoji and its skin tone.</summary>
    private const string TONE_MARK = "::";

    /// <summary>The characters names have besides letters and digits.</summary>
    private const string SIGNS = "_-+'";

    /// <summary>The name in <paramref name="written" />, such as ":wave::skin-tone-2:", without colons, skin tone and capitals.</summary>
    public static string NameIn(string written) => written.Trim().Trim(MARK).Split(TONE_MARK)[0].ToLowerInvariant();

    /// <summary>The emoji named <paramref name="name" /> as people write it in Slack, such as ":wave:".</summary>
    public static string Written(string name) => $"{MARK}{name}{MARK}";

    /// <summary>Whether <paramref name="name" /> can be the name of an emoji, the workspace's own included.</summary>
    public static bool IsName(string name) => name.Length is > 0 and <= MAX_NAME_LENGTH && name.All(letter => char.IsLetterOrDigit(letter) || SIGNS.Contains(letter));
}

namespace Hasana.Domain.Search;

/// <summary>How well the name of something matches what was typed, the best first.</summary>
public enum NameMatch
{
    /// <summary>The task whose number was typed.</summary>
    Number,

    /// <summary>The whole name.</summary>
    Whole,

    /// <summary>The start of the name.</summary>
    Start,

    /// <summary>The start of a later word, which what was typed goes on from.</summary>
    Word,

    /// <summary>Another way search finds it by.</summary>
    Part,
}

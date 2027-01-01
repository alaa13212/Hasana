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

    /// <summary>The words typed, in their order, from the start of a later word.</summary>
    Word,

    /// <summary>Every word typed, anywhere or in any order, or in what else search finds it by.</summary>
    Part,
}

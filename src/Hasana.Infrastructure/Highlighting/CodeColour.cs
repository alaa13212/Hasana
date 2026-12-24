namespace Hasana.Infrastructure.Highlighting;

/// <summary>What a coloured part of code is; the page gives each its colour.</summary>
internal enum CodeColour
{
    Comment,
    Text,
    Keyword,
    Number,
    Type,
    Function,
    Tag,
    Attribute,
    Heading,
    Added,
    Removed,
}

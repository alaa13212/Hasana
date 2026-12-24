using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Highlighting;

namespace Hasana.Infrastructure.Tests;

public sealed class CodeLanguagesTests
{
    /// <summary>The endings of code files that show without colours.</summary>
    private static readonly string[] PLAIN = [".erl", ".ex", ".exs", ".gd", ".gql", ".graphql", ".hs", ".kt", ".kts", ".po", ".pot", ".proto", ".scala", ".sln", ".tf", ".wgsl"];

    /// <summary>The names of languages that no file ends in.</summary>
    private static readonly string[] NO_ENDINGS = ["shell", "console", "golang"];

    [Fact]
    public void Every_code_file_the_viewer_opens_has_colours_but_the_known_plain_ones() =>
        Assert.Equal(PLAIN, AttachmentMedia.ExtensionsOf(AttachmentTextKind.Code).Where(extension => CodeLanguages.ScopeOf(extension) is null));

    [Fact]
    public void Every_ending_added_to_the_languages_opens_as_code() =>
        Assert.Equal(NO_ENDINGS, CodeLanguages.EXTRA_NAMES.Select(extra => extra.Name).Where(name => AttachmentMedia.Of($"file.{name}").Text != AttachmentTextKind.Code));
}

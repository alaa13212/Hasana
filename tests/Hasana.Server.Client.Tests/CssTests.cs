using System.Text.RegularExpressions;

namespace Hasana.Server.Client.Tests;

/// <summary>Keeps the stylesheets mirrorable for Arabic and usable at phone width.</summary>
public sealed partial class CssTests
{
    private const int PHONE_WIDTH_PX = 320;

    public static readonly TheoryData<string> STYLESHEETS = new(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "css"), "*.css").Select(Path.GetFileName)!);

    [Theory]
    [MemberData(nameof(STYLESHEETS))]
    public void Stylesheets_use_logical_properties_only(string stylesheet)
    {
        string css = Read(stylesheet);

        Assert.Empty(PhysicalProperty().Matches(css));
    }

    [Theory]
    [MemberData(nameof(STYLESHEETS))]
    public void Nothing_is_fixed_wider_than_a_phone(string stylesheet)
    {
        string css = Read(stylesheet);

        Assert.DoesNotContain(FixedSize().Matches(css), match => int.Parse(match.Groups["px"].Value) > PHONE_WIDTH_PX);
    }

    private static string Read(string stylesheet) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "css", stylesheet));

    [GeneratedRegex(@"(?<![\w-])(left|right|top|bottom|width|height|(margin|padding|border)-(left|right|top|bottom)|float|clear)\s*:|text-align\s*:\s*(left|right)")]
    private static partial Regex PhysicalProperty();

    [GeneratedRegex(@"(?:inline-size|min-inline-size)\s*:\s*(?<px>\d+)px")]
    private static partial Regex FixedSize();
}

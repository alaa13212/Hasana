using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TextExtensionsTests
{
    [Theory]
    [InlineData("Huda Karim", "H\u200CK")]
    [InlineData("huda", "H")]
    [InlineData(" Huda  bint Karim ", "H\u200CB")]
    [InlineData("", "")]
    public void Initials_are_the_first_letters_of_the_first_two_words(string name, string initials) => Assert.Equal(initials, name.Initials());
}

using Hasana.Domain.Tasks;

namespace Hasana.Domain.Tests;

public sealed class BracketedWordsTests
{
    [Theory]
    [InlineData("[Bug][Medium] Confusing win state", "Confusing win state")]
    [InlineData("Confusing [ Bug ] [Medium] win state [Bug]", "Confusing win state")]
    [InlineData("[Bug] [WIP] Confusing win state", "[WIP] Confusing win state")]
    [InlineData("[WIP]  Confusing []  win [state", "[WIP]  Confusing []  win [state")]
    [InlineData("[[Bug]] Confusing win state", "[ ] Confusing win state")]
    [InlineData("[Bug]", "")]
    public void Brackets_with_accepted_words_leave_the_name_and_the_rest_stays(string name, string expected) =>
        Assert.Equal(expected, BracketedWords.TakeOut(name, words => words is "Bug" or "Medium"));
}

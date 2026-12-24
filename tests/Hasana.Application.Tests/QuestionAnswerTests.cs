using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

public sealed class QuestionAnswerTests
{
    [Theory]
    [InlineData("Ten chars!", false)]
    [InlineData("**Ten chars!**", false)]
    [InlineData("**Ten chars!!**", true)]
    [InlineData("[Ten chars!](https://example.com/a/long/address)", false)]
    [InlineData("[@Sara Alii](hasana:person/1234567890)", false)]
    [InlineData("[@Sara Aliii](hasana:person/1234567890)", true)]
    [InlineData("- Red\n- Green", false)]
    [InlineData("# Ten\n\nchars!\n", false)]
    [InlineData("Ten\n\nchars!!", true)]
    [InlineData("**عشرة أحرف**", false)]
    [InlineData("`Ten chars!`", false)]
    [InlineData("5 \\* 5 = 25", false)]
    public void A_long_answer_is_held_to_the_characters_a_reader_sees(string markdown, bool isOver)
    {
        QuestionAnswer answer = Answer(FormQuestionKind.LongText);

        answer.Text = markdown;

        Assert.Equal(isOver, answer.IsOverCharacterLimit);
    }

    [Theory]
    [InlineData("**Ten ch**", false)]
    [InlineData("**Ten cha**", true)]
    public void Marks_typed_in_a_short_answer_count_since_they_show(string line, bool isOver)
    {
        QuestionAnswer answer = Answer(FormQuestionKind.ShortText);

        answer.Line = line;

        Assert.Equal(isOver, answer.IsOverCharacterLimit);
    }

    [Fact]
    public void A_long_answer_with_no_room_in_a_description_is_refused_once_without_counting_what_shows()
    {
        QuestionAnswer answer = Answer(FormQuestionKind.LongText);

        answer.Text = new string('a', TaskItem.MAX_DESCRIPTION_LENGTH + 1);

        Assert.Equal(Refusal.AnswerTooLong, Assert.Single(RefusalRules.Check(answer)).Refusal);
    }

    private static QuestionAnswer Answer(FormQuestionKind kind) =>
        new(new FormQuestionView(1, kind, FormAnswerPlace.Unlinked, "Why?", string.Empty, IsRequired: false) { Limits = new FormAnswerLimits { MaxCharacters = 10 } }, new DateOnly(2026, 12, 24));
}

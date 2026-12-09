using Hasana.Application.Refusals;
using Hasana.Application.Setup;

namespace Hasana.Application.Tests;

public sealed class SetupFormTests
{
    [Fact]
    public void A_complete_form_has_no_refusals() =>
        Assert.Empty(Complete().FindRefusals());

    [Fact]
    public void A_new_form_starts_with_a_Sunday_to_Thursday_work_week_in_English() =>
        Assert.Equal(
            [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            new SetupForm().WorkWeek);

    [Fact]
    public void A_new_form_starts_with_English_as_the_default_language() =>
        Assert.Equal("en", new SetupForm().DefaultLanguage);

    [Theory]
    [InlineData("13 characters", false)]
    [InlineData("14 characters!", true)]
    [InlineData("كلمة مرور طويلة", true)]
    [InlineData("😀😀😀😀😀😀😀😀😀😀😀😀😀😀", true)]
    [InlineData("😀😀😀😀😀😀😀", false)]
    public void A_password_needs_14_characters_and_nothing_else(string password, bool isAccepted)
    {
        SetupForm form = Complete();
        form.Password = password;

        Assert.Equal(isAccepted, !form.FindRefusals().Contains(Refusal.ShortPassword));
    }

    [Fact]
    public void Each_missing_answer_is_refused_in_the_order_the_page_asks()
    {
        SetupForm form = new() { WorkWeek = [], DefaultLanguage = "fr" };

        Assert.Equal(
            [
                Refusal.MissingOrganisationName, Refusal.UnknownTimeZone, Refusal.EmptyWorkWeek, Refusal.UnlistedLanguage,
                Refusal.MissingName, Refusal.InvalidEmail, Refusal.ShortPassword,
            ],
            form.FindRefusals());
    }

    [Theory]
    [InlineData("Arab Standard Time")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("   ")]
    public void A_time_zone_must_be_an_IANA_time_zone(string timeZone)
    {
        SetupForm form = Complete();
        form.TimeZone = timeZone;

        Assert.Equal([Refusal.UnknownTimeZone], form.FindRefusals());
    }

    [Theory]
    [InlineData("huda")]
    [InlineData("huda@")]
    [InlineData("Huda <huda@alnoor.example>")]
    public void An_email_must_be_a_bare_address(string email)
    {
        SetupForm form = Complete();
        form.AdminEmail = email;

        Assert.Equal([Refusal.InvalidEmail], form.FindRefusals());
    }

    [Fact]
    public void A_name_longer_than_the_limit_is_refused()
    {
        SetupForm form = Complete();
        form.OrganisationName = new string('x', SetupForm.MAX_NAME_LENGTH + 1);

        Assert.Equal([Refusal.MissingOrganisationName], form.FindRefusals());
    }

    private static SetupForm Complete() => new()
    {
        OrganisationName = "Al-Noor Studio",
        TimeZone = "Asia/Riyadh",
        DefaultLanguage = "ar",
        AdminName = "Huda Al-Harbi",
        AdminEmail = "huda@alnoor.example",
        Password = "correct horse battery staple",
    };
}

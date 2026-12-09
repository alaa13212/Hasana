using System.Text.Json;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.Validation;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

public sealed class SetupFormTests
{
    [Fact]
    public void A_complete_form_has_no_refusals() =>
        Assert.Empty(RefusalsOf(Complete()));

    [Fact]
    public void A_new_form_starts_with_a_Sunday_to_Thursday_work_week_in_English() =>
        Assert.Equal(
            [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday],
            new SetupForm().WorkWeek);

    [Fact]
    public void A_new_form_starts_with_English_as_the_default_language() =>
        Assert.Same(Language.ENGLISH, new SetupForm().DefaultLanguage);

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

        Assert.Equal(isAccepted, !RefusalsOf(form).Contains(Refusal.ShortPassword));
    }

    [Fact]
    public void Each_missing_answer_is_refused_in_the_order_the_page_asks()
    {
        SetupForm form = new() { WorkWeek = [], DefaultLanguage = null };

        Assert.Equal(
            [
                Refusal.MissingOrganisationName, Refusal.UnknownTimeZone, Refusal.InvalidWorkWeek, Refusal.UnlistedLanguage,
                Refusal.MissingName, Refusal.InvalidEmail, Refusal.ShortPassword,
            ],
            RefusalsOf(form));
    }

    [Theory]
    [InlineData("ar", false)]
    [InlineData("fr", true)]
    public void A_language_code_sent_over_the_API_is_refused_unless_it_is_listed(string code, bool isRefused)
    {
        string json = RemoteJson.ToElement(Complete()).GetRawText().Replace("\"defaultLanguage\":\"ar\"", $"\"defaultLanguage\":\"{code}\"");

        SetupForm received = JsonSerializer.Deserialize<SetupForm>(json, RemoteJson.OPTIONS)!;

        Assert.Equal(isRefused, RefusalsOf(received).Contains(Refusal.UnlistedLanguage));
    }

    [Fact]
    public void A_work_week_with_a_day_that_is_not_a_day_of_the_week_is_refused()
    {
        SetupForm form = Complete();
        form.WorkWeek = [DayOfWeek.Monday, (DayOfWeek)9];

        Assert.Equal([Refusal.InvalidWorkWeek], RefusalsOf(form));
    }

    [Theory]
    [InlineData("Arab Standard Time")]
    [InlineData("Mars/Olympus_Mons")]
    [InlineData("   ")]
    public void A_time_zone_must_be_an_IANA_time_zone(string timeZone)
    {
        SetupForm form = Complete();
        form.TimeZone = timeZone;

        Assert.Equal([Refusal.UnknownTimeZone], RefusalsOf(form));
    }

    [Theory]
    [InlineData("huda")]
    [InlineData("huda@")]
    [InlineData("Huda <huda@alnoor.example>")]
    public void An_email_must_be_a_bare_address(string email)
    {
        SetupForm form = Complete();
        form.AdminEmail = email;

        Assert.Equal([Refusal.InvalidEmail], RefusalsOf(form));
    }

    [Fact]
    public void A_name_longer_than_the_limit_is_refused()
    {
        SetupForm form = Complete();
        form.OrganisationName = new string('x', DisplayName.MAX_LENGTH + 1);

        Assert.Equal([Refusal.MissingOrganisationName], RefusalsOf(form));
    }

    private static IReadOnlyList<Refusal> RefusalsOf(SetupForm form) =>
        RefusalRules.Check(form).Select(found => found.Refusal).ToList();

    private static SetupForm Complete() => new()
    {
        OrganisationName = "Al-Noor Studio",
        TimeZone = "Asia/Riyadh",
        DefaultLanguage = Language.ARABIC,
        AdminName = "Huda Al-Harbi",
        AdminEmail = "huda@alnoor.example",
        Password = "correct horse battery staple",
    };
}

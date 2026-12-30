using System.ComponentModel.DataAnnotations;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.Validation;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tests;

public sealed class RefusalRulesTests
{
    [Fact]
    public void A_refusal_belongs_to_the_answer_whose_rule_gives_it() =>
        Assert.Equal(nameof(SetupForm.TimeZone), RefusalRules.FieldOf(typeof(SetupForm), Refusal.UnknownTimeZone));

    [Fact]
    public void A_refusal_no_rule_gives_belongs_to_no_answer() =>
        Assert.Null(RefusalRules.FieldOf(typeof(SetupForm), Refusal.AlreadySetUp));

    [Fact]
    public void Each_failed_rule_names_its_answer()
    {
        SetupForm form = new()
        {
            OrganisationName = "Al-Noor Studio",
            TimeZone = "Asia/Riyadh",
            DefaultLanguage = Language.ARABIC,
            AdminName = "Huda Al-Harbi",
            AdminEmail = "huda@alnoor.example",
        };

        Assert.Equal([new FieldRefusal(nameof(SetupForm.Password), Refusal.ShortPassword)], RefusalRules.Check(form));
    }

    [Fact]
    public void Enforcing_the_rules_refuses_with_the_first_failed_rule()
    {
        SetupForm form = new() { TimeZone = "Asia/Riyadh", DefaultLanguage = Language.ENGLISH };

        RefusedException refused = Assert.Throws<RefusedException>(() => RefusalRules.Enforce(form));

        Assert.Equal(Refusal.MissingOrganisationName, refused.Reason);
    }

    [Fact]
    public void Enforcing_the_rules_of_a_complete_form_refuses_nothing()
    {
        SetupForm form = new()
        {
            OrganisationName = "Al-Noor Studio",
            TimeZone = "Asia/Riyadh",
            DefaultLanguage = Language.ARABIC,
            AdminName = "Huda Al-Harbi",
            AdminEmail = "huda@alnoor.example",
            Password = "a long enough password",
        };

        RefusalRules.Enforce(form);
    }

    [Fact]
    public void Data_annotations_validation_runs_the_same_rules()
    {
        SetupForm form = new() { TimeZone = "Asia/Riyadh", DefaultLanguage = Language.ENGLISH };
        List<ValidationResult> results = new();

        Assert.False(Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true));
        Assert.Equal(
            RefusalRules.Check(form).Select(found => (found.Field, found.Refusal.ToString())),
            results.Select(result => (result.MemberNames.Single(), result.ErrorMessage!)));
    }

    [Fact]
    public void Data_annotations_validation_skips_the_rules_that_do_not_hold()
    {
        SetupForm form = new() { TimeZone = "Asia/Riyadh", DefaultLanguage = Language.ENGLISH, ShouldAdminUseProvider = true };
        List<ValidationResult> results = new();

        Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true);

        Assert.Equal(
            RefusalRules.Check(form).Select(found => (found.Field, found.Refusal.ToString())),
            results.Select(result => (result.MemberNames.Single(), result.ErrorMessage!)));
        Assert.DoesNotContain(results, result => result.MemberNames.Contains(nameof(SetupForm.Password)));
    }

    [Theory]
    [InlineData(CustomFieldKind.Text, true)]
    [InlineData(CustomFieldKind.Number, true)]
    [InlineData(CustomFieldKind.Dropdown, true)]
    [InlineData(CustomFieldKind.Date, false)]
    [InlineData(CustomFieldKind.Duration, false)]
    public void A_Portfolio_field_is_a_text_a_number_or_a_Dropdown(CustomFieldKind kind, bool isTaken) =>
        Assert.Equal(isTaken ? [] : [new FieldRefusal(nameof(NewPortfolioFieldForm.Kind), Refusal.UnknownFieldKind)], RefusalRules.Check(new NewPortfolioFieldForm { Name = "Phase", Kind = kind, OptionNames = kind == CustomFieldKind.Dropdown ? ["Design"] : [] }));
}

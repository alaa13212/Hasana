using System.ComponentModel.DataAnnotations;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.Validation;
using Hasana.Domain.Localisation;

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
    public void Data_annotations_validation_runs_the_same_rules()
    {
        SetupForm form = new() { TimeZone = "Asia/Riyadh", DefaultLanguage = Language.ENGLISH };
        List<ValidationResult> results = new();

        Assert.False(Validator.TryValidateObject(form, new ValidationContext(form), results, validateAllProperties: true));
        Assert.Equal(
            RefusalRules.Check(form).Select(found => (found.Field, found.Refusal.ToString())),
            results.Select(result => (result.MemberNames.Single(), result.ErrorMessage!)));
    }
}

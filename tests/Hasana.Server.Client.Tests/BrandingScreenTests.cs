using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Branding;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Domain.Organisations;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class BrandingScreenTests : LocalisedContextBase
{
    private const string PREVIEW = "data:image/png;base64,AAAA";

    [Theory]
    [InlineData("en", "Sign in to Al-Noor on Hasana")]
    [InlineData("ar", "تسجيل الدخول إلى Al-Noor على Hasana")]
    public void The_sign_in_page_names_the_organisation(string code, string title)
    {
        UseLanguage(code);
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
    }

    [Fact]
    public void Hasanas_mark_and_name_lead_with_the_organisations_logo_and_name_under_them()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", LogoId = 3, DarkLogoId = 4 });

        IRenderedComponent<Brand> brand = Render<Brand>();

        Assert.Equal("Hasana", brand.Find(".brand").TextContent.Trim());
        Assert.Equal("Al-Noor", brand.Find(".brand-organisation").TextContent.Trim());
        Assert.Equal(BrandingRoutes.LogoPathOf(3), brand.Find("img.is-light-only").GetAttribute("src"));
        Assert.Equal(BrandingRoutes.LogoPathOf(4), brand.Find("img.is-dark-only").GetAttribute("src"));
    }

    [Fact]
    public void The_top_bar_of_a_phone_shows_the_logo_or_else_the_name()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });

        Assert.Equal("Al-Noor", Render<OrganisationMark>().Find("span").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Branding", "Contrast 1.4 to 1. At least 4.5 to 1 is needed.")]
    [InlineData("ar", "الهوية البصرية", "التباين 1.4 إلى 1، والمطلوب 4.5 إلى 1 على الأقل.")]
    public void A_faint_colour_shows_its_contrast_and_a_shade_to_take_with_one_click(string code, string heading, string contrast)
    {
        UseLanguage(code);
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        Assert.Equal(heading, section.Find("h2").TextContent);

        section.Find("#colour").Change("#ffd400");

        Assert.Equal(contrast, section.Find("#colour-contrast span").TextContent);
        section.Find("#colour-use-shade").Click();
        BrandColour taken = BrandColour.Parse(section.Find("#colour").GetAttribute("value"))!.Value;
        Assert.True(taken.IsReadableIn(ColourMode.Light));
        Assert.Empty(section.FindAll("#colour-contrast"));
    }

    [Theory]
    [InlineData("colour", "#0b5cad", "dark-colour", ColourMode.Dark)]
    [InlineData("dark-colour", "#8ab4f8", "colour", ColourMode.Light)]
    public void Setting_one_colour_fills_the_other_with_a_shade_that_reads(string set, string hex, string filled, ColourMode mode)
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();

        section.Find($"#{set}").Change(hex);

        Assert.True(BrandColour.Parse(section.Find($"#{filled}").GetAttribute("value"))!.Value.IsReadableIn(mode));
    }

    [Fact]
    public void The_matching_colour_follows_until_the_admin_edits_it()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        section.Find("#colour").Change("#b00020");
        string? redShade = section.Find("#dark-colour").GetAttribute("value");

        section.Find("#colour").Change("#0b5cad");
        Assert.NotEqual(redShade, section.Find("#dark-colour").GetAttribute("value"));

        section.Find("#dark-colour").Change("#8ab4f8");
        section.Find("#colour").Change("#b00020");
        Assert.Equal("#8ab4f8", section.Find("#dark-colour").GetAttribute("value"));
        Assert.Equal("#b00020", section.Find("#colour").GetAttribute("value"));
    }

    [Fact]
    public void An_emptied_colour_is_no_longer_the_admins_own()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        section.Find("#colour").Change("#0b5cad");
        section.Find("#colour").Change("");
        section.Find("#dark-colour").Change("#ff8a80");
        string? first = section.Find("#colour").GetAttribute("value");

        section.Find("#dark-colour").Change("#8ab4f8");

        Assert.NotEqual(first, section.Find("#colour").GetAttribute("value"));
    }

    [Fact]
    public void A_saved_matching_shade_still_follows()
    {
        string shade = BrandColour.Parse("#b00020")!.Value.ReadableShadeIn(ColourMode.Dark).Hex;
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", Colour = "#b00020", DarkColour = shade });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();

        section.Find("#colour").Change("#0b5cad");

        Assert.NotEqual(shade, section.Find("#dark-colour").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Choose a file")]
    [InlineData("ar", "اختر ملفًا")]
    public void The_logo_is_picked_by_a_button_in_Hasanas_words(string code, string words)
    {
        UseLanguage(code);
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });

        IElement input = Render<BrandingSection>().Find("#logo");

        Assert.Equal(words, input.ParentElement!.TextContent.Trim());
    }

    [Fact]
    public void Saving_sends_the_picked_logo_and_gives_the_page_the_new_branding()
    {
        UseLanguage("en");
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        Branding.Picked = new PickedLogo(new LogoUpload { Content = [1] }, PREVIEW);
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        Assert.True(section.Find("#dark-logo").HasAttribute("disabled"));

        section.Find("#logo").Change("logo.png");
        Assert.Equal(PREVIEW, section.Find("#logo-preview").GetAttribute("src"));
        Assert.False(section.Find("#dark-logo").HasAttribute("disabled"));
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", LogoId = 7 });
        section.Find("#branding-form").Submit();

        BrandingForm sent = Assert.Single(Server.Sent<IOrganisationBrandingService, BrandingForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal([1], sent.Logo!.Content);
        Assert.Equal(7, Assert.Single(Branding.Applied).LogoId);
        Assert.Equal(BrandingRoutes.LogoPathOf(7), section.Find("#logo-preview").GetAttribute("src"));
        Assert.Equal("Changes saved.", section.Find("[role=status]").TextContent);
    }

    [Theory]
    [InlineData("#colour-picker")]
    [InlineData("#colour")]
    [InlineData("#logo")]
    [InlineData("#logo-remove")]
    [InlineData("#remove-colours")]
    public void The_note_that_the_branding_was_saved_goes_with_the_next_change(string changed)
    {
        UseLanguage("en");
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", LogoId = 7, Colour = "#0a5c36", DarkColour = "#7fd1a5" });
        Branding.Picked = new PickedLogo(new LogoUpload { Content = [1] }, PREVIEW);
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        section.Find("#branding-form").Submit();
        Assert.Equal("Changes saved.", section.Find("#branding-saved").TextContent);

        if (changed.Contains("remove", StringComparison.Ordinal))
            section.Find(changed).Click();
        else
            section.Find(changed).Change("#1b4f9c");

        Assert.Empty(section.FindAll("#branding-saved"));
    }

    [Fact]
    public void The_note_that_the_branding_was_saved_goes_as_a_later_save_is_refused()
    {
        UseLanguage("en");
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        section.Find("#branding-form").Submit();
        Server.Refuse<IOrganisationBrandingService>(service => service.ChangeAsync(default!, default), Refusal.MissingOrganisationName);

        section.Find("#branding-form").Submit();

        Assert.Empty(section.FindAll("#branding-saved"));
    }

    [Fact]
    public void Removing_a_picked_main_logo_drops_the_picked_dark_one_too()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        Branding.Picked = new PickedLogo(new LogoUpload { Content = [1] }, PREVIEW);
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();
        section.Find("#logo").Change("logo.png");
        section.Find("#dark-logo").Change("dark.png");

        section.Find("#logo-remove").Click();
        section.Find("#branding-form").Submit();

        Assert.Null(Assert.Single(Server.Sent<IOrganisationBrandingService, BrandingForm>(service => service.ChangeAsync(default!, default))).DarkLogo);
    }

    [Fact]
    public void Removing_the_saved_logo_is_sent_with_the_save()
    {
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", LogoId = 7, DarkLogoId = 8 });
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();

        section.Find("#logo-remove").Click();
        Assert.Empty(section.FindAll("#logo-preview, #dark-logo-preview"));
        section.Find("#branding-form").Submit();

        Assert.True(Assert.Single(Server.Sent<IOrganisationBrandingService, BrandingForm>(service => service.ChangeAsync(default!, default))).ShouldRemoveLogo);
    }

    [Fact]
    public void A_logo_over_1_MB_is_refused_as_it_is_picked()
    {
        UseLanguage("en");
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor" });
        Branding.Picked = new PickedLogo(null, null, Refusal.LogoTooLarge);
        IRenderedComponent<BrandingSection> section = Render<BrandingSection>();

        section.Find("#logo").Change("logo.png");

        Assert.Equal("A logo is at most 1 MB.", section.Find("#logo-refusal").TextContent);
    }

    [Theory]
    [InlineData("en", "Logo", "None", "Light mode brand colour")]
    [InlineData("ar", "الشعار", "لا شيء", "لون العلامة في الوضع الفاتح")]
    public void The_change_list_shows_old_and_new_logos_as_pictures_and_colours_as_swatches(string code, string logo, string none, string colour)
    {
        UseLanguage(code);
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
        [
            new SettingChange { Setting = OrganisationSetting.Logo, From = [], To = ["7"], ChangedBy = "Huda" },
            new SettingChange { Setting = OrganisationSetting.BrandColour, From = [], To = ["#0b5cad"], ChangedBy = "Huda" },
        ]);

        IRenderedComponent<OrganisationSettingsPage> page = Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        IReadOnlyList<IElement> changes = page.FindAll("#change-list ol > li");
        Assert.Equal([logo, colour], changes.Select(change => change.QuerySelector("p")!.TextContent));
        Assert.Equal(none, changes[0].QuerySelector("dd")!.TextContent.Trim());
        Assert.Equal(BrandingRoutes.LogoPathOf(7), changes[0].QuerySelector("img")!.GetAttribute("src"));
        Assert.Equal("#0b5cad", changes[1].QuerySelector("rect")!.GetAttribute("fill"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_branding_section_fits_a_phone(string code)
    {
        UseLanguage(code);
        AnswerBranding(new OrganisationBranding { Name = "Al-Noor", LogoId = 7, Colour = "#0b5cad", DarkColour = "#8ab4f8" });

        AssertFitsAPhone(Render<BrandingSection>());
    }

    private void AnswerBranding(OrganisationBranding branding) =>
        Server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), branding);
}

using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Pictures;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Person pictures where people show, in the preferences and in the list of people.</summary>
public sealed class PersonPictureScreenTests : LocalisedContextBase
{
    private const long SARA = 7;
    private const long GONE = 8;

    private static readonly long ME = DefaultServerAnswers.ADMIN.Id;

    private readonly StubBrowserPictureCrop _crop = new() { Picked = new PickedPicture(null), Drawn = [1, 2, 3] };
    private readonly StubBrowserElements _elements = new();

    public PersonPictureScreenTests()
    {
        Services.AddSingleton<IBrowserPictureCrop>(_crop);
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IPersonPictureService, PersonPictureForm>(service => service.UploadAsync(default!, default), _ => AnswerPictures((ME, 31)));
        Server.Answer<IPersonPictureService, long>(service => service.RemoveAsync(0, default), _ => AnswerPictures());
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(ME, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(SARA, "Sara Al-Qahtani", "sara@alnoor.example", false, false),
            new ListedPerson(GONE, "Adel Nasser", "adel@alnoor.example", false, true),
        ]);
    }

    [Fact]
    public async Task An_avatar_shows_the_picture_of_its_person_in_the_size_it_needs_and_the_new_one_once_it_changes()
    {
        AnswerPictures((SARA, 21));
        IRenderedComponent<PersonAvatar> small = RenderAvatar(SARA, isSmall: true);
        IRenderedComponent<PersonAvatar> large = RenderAvatar(SARA, isSmall: false);
        IRenderedComponent<PersonAvatar> other = RenderAvatar(GONE, isSmall: true);
        Assert.Empty(small.FindAll("img"));

        Render<PictureKeeper>();

        small.WaitForAssertion(() => Assert.Equal("/api/app/people/pictures/21/Small", AddressIn(small)));
        Assert.Equal("/api/app/people/pictures/21/Large", AddressIn(large));
        Assert.Empty(other.FindAll("img"));
        Assert.Equal("S\u200CA", other.Find(".avatar-initials").GetAttribute("data-initials"));
        Assert.Single(Server.CallsTo<IPersonPictureService>(service => service.GetPicturesAsync(default)));

        AnswerPictures((SARA, 22));
        await small.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(LiveItem.PersonPictures));

        small.WaitForAssertion(() => Assert.Equal("/api/app/people/pictures/22/Small", AddressIn(small)));

        AnswerPictures();
        await small.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(LiveItem.PersonPictures));

        small.WaitForAssertion(() => Assert.Empty(small.FindAll("img")));
    }

    [Theory]
    [InlineData("en", "Upload a picture", "Change picture", "Remove picture")]
    [InlineData("ar", "ارفع صورة", "تغيير الصورة", "إزالة الصورة")]
    public void Someone_uploads_the_part_of_a_picture_they_chose_and_removes_it(string code, string upload, string change, string remove)
    {
        UseLanguage(code);
        AnswerPictures();
        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN);
        Assert.Equal(upload, page.Find(".picture-pick").TextContent.Trim());
        Assert.Empty(page.FindAll("#remove-picture"));

        page.Find("#picture-file").Change("me.png");
        Assert.Equal(["picture-crop"], _elements.OpenedDialogs);
        page.Find("#save-picture").Click();

        PersonPictureForm sent = Assert.Single(Server.Sent<IPersonPictureService, PersonPictureForm>(service => service.UploadAsync(default!, default)));
        Assert.Equal([1, 2, 3], sent.Content);
        Assert.Equal(["picture-crop"], _elements.ClosedDialogs);
        Assert.Equal("/api/app/people/pictures/31/Large", page.Find(".own-picture img").GetAttribute("src"));
        Assert.Equal(change, page.Find(".picture-pick").TextContent.Trim());
        Assert.Equal(remove, page.Find("#remove-picture").TextContent.Trim());
        AssertFitsAPhone(page);

        Server.Answer<IPersonPictureService>(service => service.RemoveOwnAsync(default));
        AnswerPictures();
        page.Find("#remove-picture-confirm").Click();

        Assert.Single(Server.CallsTo<IPersonPictureService>(service => service.RemoveOwnAsync(default)));
        Assert.Empty(page.FindAll(".own-picture img"));
        Assert.Equal(upload, page.Find(".picture-pick").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Use the picture you uploaded", "Use the picture from your sign-in account")]
    [InlineData("ar", "استخدم الصورة التي رفعتها", "استخدم الصورة من حساب تسجيل الدخول")]
    public void Someone_sees_their_pictures_that_do_not_show_and_picks_one(string code, string uploaded, string provided)
    {
        UseLanguage(code);
        AnswerPictures();
        AnswerPickable(new PickablePersonPicture(PersonPictureSource.Upload, 41), new PickablePersonPicture(PersonPictureSource.Provider, 42));
        Server.Answer<IPersonPictureService, PersonPictureSource>(service => service.PickAsync(default, default), _ =>
        {
            AnswerPictures((ME, 42));
            AnswerPickable(new PickablePersonPicture(PersonPictureSource.Upload, 41));
        });
        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN);
        Assert.Equal([uploaded, provided], page.FindAll(".picture-choice").Select(choice => choice.TextContent.Trim()));
        Assert.Equal("/api/app/people/pictures/42/Small", page.Find("#pick-picture-Provider img").GetAttribute("src"));
        AssertFitsAPhone(page);

        page.Find("#pick-picture-Provider").Click();

        Assert.Equal([PersonPictureSource.Provider], Server.Sent<IPersonPictureService, PersonPictureSource>(service => service.PickAsync(default, default)));
        Assert.Equal("/api/app/people/pictures/42/Large", page.Find(".own-picture > .avatar-initials img").GetAttribute("src"));
        Assert.Equal(uploaded, Assert.Single(page.FindAll(".picture-choice")).TextContent.Trim());
    }

    [Fact]
    public void Someone_without_another_picture_is_offered_none()
    {
        AnswerPictures((ME, 31));

        Assert.Empty(RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN).FindAll(".picture-choice"));
    }

    [Fact]
    public void A_picture_that_is_gone_says_so_and_is_offered_no_more()
    {
        UseLanguage("en");
        AnswerPictures();
        AnswerPickable(new PickablePersonPicture(PersonPictureSource.Provider, 42));
        Server.Refuse<IPersonPictureService>(service => service.PickAsync(default, default), Refusal.UnknownPersonPicture);
        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN);

        AnswerPickable();
        page.Find("#pick-picture-Provider").Click();

        Assert.Equal("This picture is no longer here. Choose another one.", page.Find("#preferences-picture [role=alert]").TextContent);
        Assert.Empty(page.FindAll(".picture-choice"));
    }

    [Theory]
    [InlineData("en", Refusal.InvalidPersonPicture, "Hasana cannot read this file as a picture. Choose a JPEG, PNG, WebP, GIF or BMP.")]
    [InlineData("en", Refusal.SvgPersonPicture, "An SVG cannot be your picture. Choose a JPEG, PNG, WebP, GIF or BMP.")]
    [InlineData("en", Refusal.PersonPictureTooLarge, "This file is too large. A picture is at most 15 MB.")]
    [InlineData("ar", Refusal.PersonPictureTooLarge, "هذا الملف كبير جدًا. حجم الصورة 15 ميغابايت على الأكثر.")]
    public void A_file_that_cannot_be_used_says_why_and_opens_nothing(string code, Refusal refusal, string words)
    {
        UseLanguage(code);
        AnswerPictures();
        _crop.Picked = new PickedPicture(refusal);
        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN);

        page.Find("#picture-file").Change("me.svg");

        Assert.Equal(words, page.Find("#preferences-picture [role=alert]").TextContent);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void A_picture_the_server_refuses_says_why_in_the_dialog_which_stays_open()
    {
        UseLanguage("en");
        AnswerPictures();
        Server.Refuse<IPersonPictureService>(service => service.UploadAsync(default!, default), Refusal.InvalidPersonPicture);
        IRenderedComponent<PreferencesPage> page = RenderSignedIn<PreferencesPage>(DefaultServerAnswers.ADMIN);

        page.Find("#picture-file").Change("me.png");
        page.Find("#save-picture").Click();

        Assert.StartsWith("Hasana cannot read this file", page.Find("#picture-crop [role=alert]").TextContent);
        Assert.Empty(_elements.ClosedDialogs);
        page.Find("#picture-crop").TriggerEvent("onclose", new EventArgs());
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Equal(1, _crop.Clears);
    }

    [Theory]
    [InlineData("en", "Remove picture", "Remove the picture of \u2068Adel Nasser\u2069?")]
    [InlineData("ar", "إزالة الصورة", "هل تريد إزالة صورة \u2068Adel Nasser\u2069؟")]
    public async Task A_workspace_admin_removes_the_picture_of_someone_deactivated(string code, string remove, string title)
    {
        UseLanguage(code);
        AnswerPictures((GONE, 21));
        IRenderedComponent<PeoplePage> page = RenderSignedIn<PeoplePage>(DefaultServerAnswers.ADMIN);
        page.Find($"#person-actions-{GONE}-button").Click();
        Assert.Empty(page.FindAll($"#remove-picture-{GONE}"));
        page.Find($"#person-actions-{GONE}-button").Click();
        await page.InvokeAsync(() => Services.GetRequiredService<IPersonPictureAddresses>().ReloadAsync());

        Assert.All(page.FindAll("#people .list-row"), row => Assert.Contains("row-linked", row.ClassList));
        page.Find($"#person-actions-{SARA}-button").Click();
        Assert.Empty(page.FindAll($"#remove-picture-{SARA}"));
        page.Find($"#person-actions-{GONE}-button").Click();
        Assert.Empty(page.FindAll($"#deactivate-{GONE}"));
        Assert.Equal(remove, page.Find($"#remove-picture-{GONE}").TextContent.Trim());
        page.Find($"#remove-picture-{GONE}").Click();
        Assert.Equal(["remove-person-picture"], _elements.OpenedDialogs);
        Assert.Equal(title, page.Find("#remove-person-picture .dialog-title").TextContent);
        page.Find("#remove-person-picture-confirm").Click();

        Assert.Equal([GONE], Server.Sent<IPersonPictureService, long>(service => service.RemoveAsync(0, default)));
        page.Find($"#person-actions-{GONE}-button").Click();
        Assert.Empty(page.FindAll($"#remove-picture-{GONE}"));
        Assert.Empty(page.FindAll($"#person-{GONE} img"));
    }

    private static string? AddressIn(IRenderedComponent<PersonAvatar> avatar) => avatar.Find("img").GetAttribute("src");

    private IRenderedComponent<PersonAvatar> RenderAvatar(long personId, bool isSmall) =>
        Render<PersonAvatar>(avatar => avatar.Add(shown => shown.PersonId, personId).Add(shown => shown.Name, "Sara Al-Qahtani").Add(shown => shown.IsSmall, isSmall));

    private void AnswerPickable(params PickablePersonPicture[] pickable) =>
        Server.Answer<IPersonPictureService, IReadOnlyList<PickablePersonPicture>>(service => service.GetPickableAsync(default), pickable);

    private void AnswerPictures(params (long PersonId, long PictureId)[] pictures) =>
        Server.Answer<IPersonPictureService, IReadOnlyList<ShownPersonPicture>>(service => service.GetPicturesAsync(default),
            pictures.Select(picture => new ShownPersonPicture(picture.PersonId, picture.PictureId)).ToList());
}

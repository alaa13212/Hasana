using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.People;

/// <summary>A person who works in the workspace.</summary>
[Index(nameof(Email), IsUnique = true)]
[Index(nameof(ProviderSubject), IsUnique = true)]
public sealed class Person : INamed, ISearchable
{
    /// <summary>The longest subject OpenID Connect allows.</summary>
    private const int MAX_PROVIDER_SUBJECT_LENGTH = 255;

    /// <summary>Whether a person acts as a workspace admin, which a deactivated one never does.</summary>
    public static readonly Expression<Func<Person, bool>> IS_ACTIVE_WORKSPACE_ADMIN = person => person.IsWorkspaceAdmin && person.DeactivatedAt == null;

    /// <summary>Whether the sign-in provider last gave another email for a person than <see cref="Email" />.</summary>
    public static readonly Expression<Func<Person, bool>> HAS_OUTDATED_EMAIL = person => person.ProviderEmail != null && person.ProviderEmail != person.Email;

    /// <summary><see cref="IsWithoutAuthenticatorCode" />, as the database reads it.</summary>
    public static readonly Expression<Func<Person, bool>> IS_WITHOUT_AUTHENTICATOR_CODE = person => person.PasswordHash != null && person.EncryptedAuthenticatorSecret == null;

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email the person signs in with, normalised by <see cref="EmailAddress.Normalise" />.</summary>
    [StringLength(EmailAddress.MAX_LENGTH)] public string Email { get; set; } = string.Empty;

    /// <summary>Whether the person was made a workspace admin, which deactivation leaves as it was; <see cref="IS_ACTIVE_WORKSPACE_ADMIN" /> says whether they act as one.</summary>
    public bool IsWorkspaceAdmin { get; set; }

    /// <summary>The hash of the person's password account's password, or null when they have no password account.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>The language the person reads Hasana in, which their emails and notices use.</summary>
    public Language Language { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>Whether the Shortcuts that are plain letters or signs, or Shift pressed twice, work for the person.</summary>
    public bool HasLetterShortcuts { get; set; } = true;

    /// <summary>
    ///     The subject of the person's account at the sign-in provider, set on their first provider sign-in; null until
    ///     then.
    /// </summary>
    [StringLength(MAX_PROVIDER_SUBJECT_LENGTH)] public string? ProviderSubject { get; set; }

    /// <summary>
    ///     The verified email the connected sign-in provider last gave for the person's account there, normalised by
    ///     <see cref="EmailAddress.Normalise" />, also when Hasana refused it; null while it has given none.
    /// </summary>
    [StringLength(EmailAddress.MAX_LENGTH)] public string? ProviderEmail { get; set; }

    /// <summary>Whether the person's last sign-in through a sign-in provider brought a refresh token; null until one, and again when another provider takes the place of one that did.</summary>
    public bool? DidProviderGiveRefreshToken { get; set; }

    /// <summary>The person's authenticator code's secret, sealed so only Hasana reads it, or null when they have no authenticator code.</summary>
    public string? EncryptedAuthenticatorSecret { get; set; }

    /// <summary>The step of the last authenticator code accepted, so a code works once; null until one is.</summary>
    public long? AuthenticatorLastStep { get; set; }

    /// <summary>How many authenticator codes, or passwords given to add one or to change the password, in a row were tried without one being right.</summary>
    public int AuthenticatorFailedAttempts { get; set; }

    /// <summary>Until when every authenticator code, or password given to add one or to change the password, is refused after too many wrong ones, or null when none is.</summary>
    public DateTimeOffset? AuthenticatorLockedUntil { get; set; }

    /// <summary>The version a session or agent connection of the person has to hold to go on; raised by a password reset or change, by adding or removing an authenticator code and by reactivating the person.</summary>
    public int SessionVersion { get; set; }

    /// <summary>How many pull requests the person had GitHub read since <see cref="PullRequestReadsSince" />, to link them or submit them again.</summary>
    public int PullRequestReads { get; set; }

    /// <summary>When the first of the <see cref="PullRequestReads" /> was, or null before any.</summary>
    public DateTimeOffset? PullRequestReadsSince { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When a workspace admin deactivated the person, or null while they are active.</summary>
    public DateTimeOffset? DeactivatedAt { get; set; }

    public bool IsDeactivated => DeactivatedAt is not null;

    public bool HasPasswordAccount => PasswordHash is not null;

    /// <summary>Whether the person has a password account or an account at the sign-in provider.</summary>
    public bool HasJoined => HasPasswordAccount || ProviderSubject is not null;

    public bool HasAuthenticatorCode => EncryptedAuthenticatorSecret is not null;

    /// <summary>Whether the person has a password account without an authenticator code.</summary>
    public bool IsWithoutAuthenticatorCode => HasPasswordAccount && !HasAuthenticatorCode;

    /// <summary>Whether the person or a workspace admin removed the person's picture, after which none shows until the person chooses one.</summary>
    public bool HasRemovedPicture { get; private set; }

    /// <summary>The source whose picture the person picked to show; null when they picked none.</summary>
    public PersonPictureSource? PickedPictureSource { get; private set; }

    /// <summary>The person's pictures, at most one from each source.</summary>
    public List<PersonPicture> Pictures { get; set; } = [];

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary>The person's name on what they did, marked "[bot]" when their agent did it.</summary>
    public string NameAs(bool isByAgent) => isByAgent ? NameByAgent(Name) : Name;

    /// <summary>The name <paramref name="name" /> on what that person's agent did.</summary>
    public static string NameByAgent(string name) => $"{name}[bot]";

    /// <summary>
    ///     Whether the person is held back until they add an authenticator code: codes are required, password sign-in is
    ///     on, and they have a password account without one.
    /// </summary>
    public bool MustAddAuthenticatorCode(bool isRequired, bool isPasswordSignInOn) =>
        isRequired && isPasswordSignInOn && IsWithoutAuthenticatorCode;

    /// <summary>Picks the picture from <paramref name="source" /> to show, also after a removal.</summary>
    public void PickPicture(PersonPictureSource source) => (HasRemovedPicture, PickedPictureSource) = (false, source);

    /// <summary>Has no picture of the person show, whichever arrives later, until one is picked.</summary>
    public void RemovePicture() => (HasRemovedPicture, PickedPictureSource) = (true, null);

    /// <summary>Folds the name and email into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name, Email);
}

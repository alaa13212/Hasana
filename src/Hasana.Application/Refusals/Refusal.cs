using Hasana.Application.Invites;

namespace Hasana.Application.Refusals;

/// <summary>A plain reason code for a request Hasana refuses, which the interface shows in the member's language.</summary>
public enum Refusal
{
    /// <summary>The install is already set up.</summary>
    AlreadySetUp,

    /// <summary>The organisation name is empty or longer than the limit.</summary>
    MissingOrganisationName,

    /// <summary>The time zone is not an IANA time zone, such as Asia/Riyadh.</summary>
    UnknownTimeZone,

    /// <summary>The work week has no days, or a value that is not a day of the week.</summary>
    InvalidWorkWeek,

    /// <summary>The language is not one Hasana lists.</summary>
    UnlistedLanguage,

    /// <summary>The person's name is empty or longer than the limit.</summary>
    MissingName,

    /// <summary>The email is not a single bare address, such as huda@example.com.</summary>
    InvalidEmail,

    /// <summary>The password is shorter than the minimum length.</summary>
    ShortPassword,

    /// <summary>No password account has this email and password.</summary>
    WrongEmailOrPassword,

    /// <summary>Only a workspace admin may do this.</summary>
    NotWorkspaceAdmin,

    /// <summary>The member capacity is not a whole number of at least 1.</summary>
    InvalidMemberCapacity,

    /// <summary>The Backlog completion window is not a whole number of days, at least 1.</summary>
    InvalidBacklogCompletionWindow,

    /// <summary>A Due date reason preset has no name or a name longer than the limit, or there are too many presets.</summary>
    InvalidDueDateReasonPreset,

    /// <summary>Two Due date reason presets have the same name.</summary>
    DuplicateDueDateReasonPreset,

    /// <summary>A Due date reason preset is named Other, which always follows the presets.</summary>
    OtherDueDateReasonPreset,

    /// <summary>The attachment size limit is under 1 megabyte or over the install's upload ceiling.</summary>
    InvalidAttachmentSizeLimit,
    /// <summary>The person invited already has a password account.</summary>
    AlreadyHasPasswordAccount,

    /// <summary>No invite waits under this id; it was accepted, or never sent.</summary>
    UnknownInvite,

    /// <summary>The invite link is not one Hasana sent, or it was used or replaced by a newer one.</summary>
    InvalidInviteLink,

    /// <summary>The invite went unused for <see cref="InviteLink.LIFETIME" />; a workspace admin can resend it.</summary>
    InviteExpired,

    /// <summary>The password reset link is not one Hasana sent, was used, or expired.</summary>
    InvalidPasswordResetLink,

    /// <summary>This install sends no email, so it cannot email a password reset link.</summary>
    EmailNotSetUp,
}

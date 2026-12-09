using System.ComponentModel.DataAnnotations;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

/// <summary>A person who works in the workspace.</summary>
[Index(nameof(Email), IsUnique = true)]
internal sealed class Person
{
    public long Id { get; set; }

    [StringLength(SetupForm.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email the person signs in with, trimmed and in lower case.</summary>
    [StringLength(SetupForm.MAX_EMAIL_LENGTH)] public string Email { get; set; } = string.Empty;

    public bool IsWorkspaceAdmin { get; set; }

    /// <summary>The hash of the person's password account's password, or null when they have no password account.</summary>
    public string? PasswordHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The form an email is stored and looked up in.</summary>
    public static string NormaliseEmail(string email) => email.Trim().ToLowerInvariant();

    public SignedInPerson ToSignedInPerson() => new(Id, Name, IsWorkspaceAdmin);
}

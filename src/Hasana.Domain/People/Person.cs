using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.People;

/// <summary>A person who works in the workspace.</summary>
[Index(nameof(Email), IsUnique = true)]
public sealed class Person
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email the person signs in with, normalised by <see cref="EmailAddress.Normalise" />.</summary>
    [StringLength(EmailAddress.MAX_LENGTH)] public string Email { get; set; } = string.Empty;

    public bool IsWorkspaceAdmin { get; set; }

    /// <summary>The hash of the person's password account's password, or null when they have no password account.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>The language the person reads Hasana in, which their emails and notices use.</summary>
    public Language Language { get; set; } = Language.WORKSPACE_DEFAULT;

    public DateTimeOffset CreatedAt { get; set; }

    public bool HasPasswordAccount => PasswordHash is not null;
}

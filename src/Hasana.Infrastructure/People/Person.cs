using System.ComponentModel.DataAnnotations;
using Hasana.Application.SignIn;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.People;

/// <summary>A person who works in the workspace.</summary>
[Index(nameof(Email), IsUnique = true)]
internal sealed class Person
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The email the person signs in with, normalised by <see cref="EmailAddress.Normalise" />.</summary>
    [StringLength(EmailAddress.MAX_LENGTH)] public string Email { get; set; } = string.Empty;

    public bool IsWorkspaceAdmin { get; set; }

    /// <summary>The hash of the person's password account's password, or null when they have no password account.</summary>
    public string? PasswordHash { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public SignedInPerson ToSignedInPerson() => new(Id, Name, IsWorkspaceAdmin);
}

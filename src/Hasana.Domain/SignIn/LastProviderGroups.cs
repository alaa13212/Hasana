using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Domain.SignIn;

/// <summary>The groups a person's last sign-in through the connected provider brought; no row when the provider sent no groups claim.</summary>
public sealed class LastProviderGroups
{
    [Key][ForeignKey(nameof(Person))] public long PersonId { get; set; }

    /// <summary>The groups' names exactly as the sign-in provider sent them, without those longer than <see cref="GroupMapping.MAX_GROUP_LENGTH" />.</summary>
    public string[] Groups { get; set; } = [];

    public Person Person { get; set; } = null!;
}

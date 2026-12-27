using Hasana.Application.People;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Extensions;

/// <summary>Text a person typed, set into interface words as a link to <paramref name="Href" />.</summary>
public sealed record LinkedText(string Text, string Href)
{
    /// <summary>The link's element id; null for none.</summary>
    public string? Id { get; init; }

    /// <summary>Runs when the link is followed.</summary>
    public EventCallback OnClick { get; init; }

    /// <summary>The name of <paramref name="person" />, linked to their page.</summary>
    public static LinkedText Of(PersonSummary person) => new(person.Name, PersonLink.PathOf(person.Id));
}

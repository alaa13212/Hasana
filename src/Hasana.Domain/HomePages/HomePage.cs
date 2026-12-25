using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;

namespace Hasana.Domain.HomePages;

/// <summary>The Home page of a person who changed its Widgets; nobody else sees it.</summary>
public sealed class HomePage
{
    [Key]
    public long PersonId { get; set; }

    [ForeignKey(nameof(PersonId))] public Person Person { get; set; } = null!;

    public List<PlacedWidget> Widgets { get; set; } = [];

    /// <summary>Its Widgets in order.</summary>
    public WidgetArrangement ToArrangement() =>
        new(Widgets.OrderBy(widget => widget.Position).Select(widget => new WidgetPlace(widget.Kind, widget.IsFullWidth, widget.TeamIds)).ToList(), true);

    /// <summary>Puts the Widgets as <paramref name="arrangement" /> has them.</summary>
    public void Arrange(WidgetArrangement arrangement)
    {
        Widgets.RemoveAll(widget => !arrangement.Holds(widget.Kind));
        foreach ((int index, WidgetPlace place) in arrangement.Places.Index())
        {
            PlacedWidget? widget = Widgets.Find(candidate => candidate.Kind == place.Kind);
            if (widget is null)
            {
                widget = new PlacedWidget { PersonId = PersonId, Kind = place.Kind };
                Widgets.Add(widget);
            }

            widget.Position = index + 1;
            widget.IsFullWidth = place.IsFullWidth;
            widget.TeamIds = place.TeamIds?.ToList();
        }
    }
}

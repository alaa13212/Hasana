using System.Text.Json.Nodes;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Reads the values of <paramref name="Fields" />, which are by their Asana ids, with times those of <paramref name="Calendar" />.</summary>
internal readonly record struct FieldReader(IReadOnlyDictionary<string, FieldMap> Fields, WorkingCalendar Calendar)
{
    /// <summary>The values that <paramref name="record" />, a task, project or portfolio, carries for the fields; each with the id of its field.</summary>
    public IEnumerable<(long FieldId, FieldAnswer Answer)> AnswersIn(JsonObject record)
    {
        foreach (JsonObject value in record["custom_fields"].RecordsOf())
        {
            if (value.GidOf() is { } gid && Fields.TryGetValue(gid, out FieldMap? field) && field.AnswerOf(value, Calendar) is { IsEmpty: false } answer)
                yield return (field.Id, answer);
        }
    }

    /// <summary>The Asana names of the fields whose durations in <paramref name="record" /> no field can hold; each with the id of its field.</summary>
    public IEnumerable<(long FieldId, string? Name)> LostDurationsIn(JsonObject record)
    {
        foreach (JsonObject value in record["custom_fields"].RecordsOf())
        {
            if (value.GidOf() is { } gid && Fields.TryGetValue(gid, out FieldMap? field) && field.IsLost(value))
                yield return (field.Id, value["name"].AsText() ?? gid);
        }
    }
}

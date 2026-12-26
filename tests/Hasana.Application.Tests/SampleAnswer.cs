using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Hasana.Domain.Localisation;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

/// <summary>Builds an answer of any type the server may send, from what the type looks like in JSON.</summary>
/// <param name="variant">Which value each part takes; in variant 0 every part that may be missing is, and every list is empty.</param>
internal sealed class SampleAnswer(int variant)
{
    /// <summary>The values a single part takes, one for each variant.</summary>
    private static readonly Dictionary<Type, object[]> VALUES = new()
    {
        [typeof(string)] = ["", "نص \"quoted\" \\ </b>\r\n\t\u0001 😀", "null", new string('ض', 300)],
        [typeof(bool)] = [false, true],
        [typeof(int)] = [0, int.MaxValue, int.MinValue],
        [typeof(long)] = [0L, long.MaxValue, long.MinValue],
        [typeof(double)] = [0d, 1.5, -1e-300, double.MaxValue],
        [typeof(decimal)] = [0m, 0.1000m, decimal.MaxValue, decimal.MinValue],
        [typeof(Guid)] = [Guid.Empty, Guid.AllBitsSet],
        [typeof(DateOnly)] = [DateOnly.MinValue, new DateOnly(2028, 2, 29), DateOnly.MaxValue],
        [typeof(TimeOnly)] = [TimeOnly.MinValue, new TimeOnly(9, 30), TimeOnly.MaxValue],
        [typeof(TimeSpan)] = [TimeSpan.Zero, TimeSpan.MaxValue, TimeSpan.MinValue],
        [typeof(DateTimeOffset)] = [DateTimeOffset.UnixEpoch, new DateTimeOffset(2026, 7, 1, 9, 30, 0, 123, TimeSpan.FromHours(3)), DateTimeOffset.MaxValue],
        [typeof(Language)] = [.. Language.LISTED],
        [typeof(JsonElement)] = [JsonElement.Parse("{}"), JsonElement.Parse("""[1,{"a":[null,"b"]}]""")],
    };

    /// <summary>The objects being built, outermost first.</summary>
    private readonly Stack<Type> _open = [];

    /// <summary>How many variants it takes to see every value of every part built so far.</summary>
    public int Variants { get; private set; } = 2;

    public JsonNode? Build(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } held)
            return variant == 0 ? null : Build(held);

        JsonTypeInfo form = RemoteJson.OPTIONS.GetTypeInfo(type);
        return form.Kind switch
        {
            JsonTypeInfoKind.Object => BuildObject(form),
            JsonTypeInfoKind.Enumerable => new JsonArray(BuildMembers(form.ElementType!)),
            JsonTypeInfoKind.Dictionary => new JsonObject(BuildMembers(form.ElementType!).Take(1).Select(member => KeyValuePair.Create(TextOf(form.KeyType!), member))),
            _ => BuildValue(type),
        };
    }

    private JsonObject BuildObject(JsonTypeInfo form)
    {
        JsonObject built = [];
        _open.Push(form.Type);
        foreach (JsonPropertyInfo part in form.Properties.Where(part => part.Get is not null))
            built[part.Name] = part.IsGetNullable && (variant == 0 || IsOpen(part.PropertyType)) ? null : Build(part.PropertyType);

        _open.Pop();
        return built;
    }

    /// <summary>Two members of a list of <paramref name="type" />, one where the list lies deep, or none where it would hold itself without end.</summary>
    private JsonNode?[] BuildMembers(Type type)
    {
        if (variant == 0 || IsOpen(type))
            return [];

        return _open.Count > 1 ? [Build(type)] : [Build(type), Build(type)];
    }

    private bool IsOpen(Type type) => _open.Count(open => open == type) > 1;

    private JsonNode? BuildValue(Type type)
    {
        object[] values = type.IsEnum ? [.. Enum.GetValuesAsUnderlyingType(type).Cast<object>().Select(value => Enum.ToObject(type, value))]
            : VALUES.GetValueOrDefault(type) ?? throw new InvalidOperationException($"Add values of {type} to {nameof(SampleAnswer)}, so that answers with it are tested.");

        Variants = Math.Max(Variants, values.Length);
        return JsonSerializer.SerializeToNode(values[variant % values.Length], type, RemoteJson.OPTIONS);
    }

    /// <summary>A value of <paramref name="type" /> as the key of a dictionary.</summary>
    private string TextOf(Type type) => BuildValue(type)!.ToString();
}

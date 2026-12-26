using System.Reflection;
using System.Text.RegularExpressions;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

public sealed partial class SecretAnswerTests
{
    /// <summary>A token only the person it was made for can use.</summary>
    private const string UNDO_TOKEN = "UndoToken";

    [GeneratedRegex("Token|Secret|Password$|PrivateKey")]
    private static partial Regex SecretName { get; }

    [Fact]
    public void Every_remote_method_whose_answer_names_a_secret_is_marked()
    {
        MethodInfo[] naming = typeof(AssemblyMarker).Assembly.GetTypes()
            .Where(type => type.GetCustomAttribute<RemoteServiceAttribute>() is not null)
            .SelectMany(service => service.GetMethods())
            .Where(method => NamesSecret(method.ReturnType, []))
            .ToArray();

        Assert.Contains(naming, method => method.Name == "InviteAsync");
        Assert.Contains(naming, method => method.Name == "StartSetupAsync");
        Assert.All(naming, method => Assert.True(IsMarked(method), $"Mark {method.DeclaringType!.Name}.{method.Name} [SecretAnswer]."));
    }

    private static bool IsMarked(MethodInfo method) =>
        method.GetCustomAttribute<SecretAnswerAttribute>() is not null || method.DeclaringType!.GetCustomAttribute<SecretAnswerAttribute>() is not null;

    /// <summary>Whether <paramref name="type" />, or a type it holds that is not in <paramref name="seen" />, has a text or key named like a secret.</summary>
    private static bool NamesSecret(Type type, HashSet<Type> seen)
    {
        if (!seen.Add(type))
            return false;
        if (type.IsArray)
            return NamesSecret(type.GetElementType()!, seen);
        if (type.GetGenericArguments().Any(argument => NamesSecret(argument, seen)))
            return true;

        return type.Namespace?.StartsWith("Hasana", StringComparison.Ordinal) == true && type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Any(property => IsSecret(property) || NamesSecret(property.PropertyType, seen));
    }

    private static bool IsSecret(PropertyInfo property) =>
        property.Name != UNDO_TOKEN && SecretName.IsMatch(property.Name) &&
        (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is Type held && (held == typeof(string) || held == typeof(Guid));
}

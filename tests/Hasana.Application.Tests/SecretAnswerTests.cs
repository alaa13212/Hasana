using System.Reflection;
using System.Text.RegularExpressions;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Tests;

public sealed partial class SecretAnswerTests
{
    /// <summary>A token only the person it was made for can use.</summary>
    private const string UNDO_TOKEN = "UndoToken";

    /// <summary>The types whose <c>Key</c> is that of a Form's link.</summary>
    private static readonly Type[] KEYED_BY_FORM_LINK = [typeof(OpenFormView), typeof(DraftedForm)];

    /// <summary>The methods left out: a search, whose answers may be compressed with the few Form link keys in them, and two whose Forms have no link.</summary>
    private static readonly string[] LEFT_OUT =
    [
        $"{nameof(ISearchService)}.{nameof(ISearchService.SearchAsync)}",
        $"{nameof(IFormService)}.{nameof(IFormService.PreviewFormAsync)}",
        $"{nameof(IProjectTemplatePartService)}.{nameof(IProjectTemplatePartService.GetFormAsync)}",
    ];

    [GeneratedRegex("Token|Secret|Password$|PrivateKey|LinkKey")]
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
        Assert.Contains(naming, method => method.Name == "GetFormsAsync");
        Assert.Contains(naming, method => method.Name == "GetFormDraftAsync");
        Assert.All(naming.Where(method => !LEFT_OUT.Contains($"{method.DeclaringType!.Name}.{method.Name}")), method => Assert.True(IsMarked(method), $"Mark {method.DeclaringType!.Name}.{method.Name} [SecretAnswer]."));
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

    private static bool IsSecret(PropertyInfo property)
    {
        Type held = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (held != typeof(string) && held != typeof(Guid))
            return false;

        return (property.Name == nameof(OpenFormView.Key) && KEYED_BY_FORM_LINK.Contains(property.DeclaringType))
               || (property.Name != UNDO_TOKEN && SecretName.IsMatch(property.Name));
    }
}

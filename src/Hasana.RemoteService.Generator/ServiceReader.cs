using System.Text;
using Hasana.RemoteService.Generator.Models;
using Microsoft.CodeAnalysis;

namespace Hasana.RemoteService.Generator;

/// <summary>Finds the remote service interfaces a compilation declares or references and describes them.</summary>
internal static class ServiceReader
{
    public const string REMOTE_SERVICE_ATTRIBUTE = "Hasana.RemoteService.RemoteServiceAttribute";
    public const string MANIFEST_ATTRIBUTE = "Hasana.RemoteService.RemoteServiceManifestAttribute";

    private const string SECRET_ANSWER_ATTRIBUTE = "Hasana.RemoteService.SecretAnswerAttribute";
    private const string AUTHORIZE_ATTRIBUTE = "Microsoft.AspNetCore.Authorization.AuthorizeAttribute";
    private const string ALLOW_ANONYMOUS_ATTRIBUTE = "Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute";
    private const string TASKS_NAMESPACE = "System.Threading.Tasks";
    private const string CANCELLATION_TOKEN = "global::System.Threading.CancellationToken";
    private const string ASYNC_SUFFIX = "Async";

    private static readonly SymbolDisplayFormat FQN = SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
        SymbolDisplayFormat.FullyQualifiedFormat.MiscellaneousOptions |
        SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static List<INamedTypeSymbol> DeclaredInterfaces(Compilation compilation, INamedTypeSymbol attribute)
    {
        List<INamedTypeSymbol> interfaces = new();
        foreach (INamedTypeSymbol type in AllTypes(compilation.Assembly.GlobalNamespace))
        {
            if (type.TypeKind == TypeKind.Interface && HasAttribute(type, attribute))
                interfaces.Add(type);
        }

        return interfaces;
    }

    public static IEnumerable<INamedTypeSymbol> ReferencedInterfaces(Compilation compilation, INamedTypeSymbol manifest)
    {
        foreach (IAssemblySymbol reference in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            foreach (AttributeData attribute in reference.GetAttributes())
            {
                if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, manifest) &&
                    attribute.ConstructorArguments.Length == 1 &&
                    attribute.ConstructorArguments[0].Value is INamedTypeSymbol { TypeKind: TypeKind.Interface } service)
                    yield return service;
            }
        }
    }

    /// <summary>
    ///     Describes the Task-returning methods. A method returning anything else gets no proxy member, so the proxy
    ///     fails to compile against its interface and the author sees the problem at once.
    /// </summary>
    public static ServiceModel Describe(INamedTypeSymbol service)
    {
        AuthModel serviceAuth = ReadAuth(service);
        string serviceRoute = TrimInterfacePrefix(service.Name);
        List<MethodModel> methods = new();
        foreach (IMethodSymbol method in service.GetMembers().OfType<IMethodSymbol>())
        {
            if (method.MethodKind != MethodKind.Ordinary ||
                method.ReturnType is not INamedTypeSymbol { Name: "Task" } returnType ||
                returnType.ContainingNamespace.ToDisplayString() != TASKS_NAMESPACE)
                continue;

            List<ParameterModel> parameters = method.Parameters.Select(DescribeParameter).ToList();
            AuthModel methodAuth = ReadAuth(method);
            methods.Add(new MethodModel(
                method.Name,
                returnType.ToDisplayString(FQN),
                returnType.TypeArguments.Length == 0 ? null : returnType.TypeArguments[0].ToDisplayString(FQN),
                parameters,
                methodAuth.HasAny ? methodAuth : serviceAuth,
                HasSecretAnswer(method) || HasSecretAnswer(service),
                $"{serviceRoute}/{TrimAsyncSuffix(method.Name)}"));
        }

        return new ServiceModel(service.ToDisplayString(FQN), Identifier(service.ToDisplayString()) + "Proxy", methods);
    }

    public static string Identifier(string name)
    {
        StringBuilder builder = new(name.Length);
        foreach (char c in name)
            builder.Append(char.IsLetterOrDigit(c) ? c : '_');
        return builder.ToString();
    }

    private static ParameterModel DescribeParameter(IParameterSymbol parameter)
    {
        string type = parameter.Type.ToDisplayString(FQN);
        return new ParameterModel(parameter.Name, type, type == CANCELLATION_TOKEN);
    }

    private static IEnumerable<INamedTypeSymbol> AllTypes(INamespaceOrTypeSymbol container)
    {
        foreach (ISymbol member in container.GetMembers())
        {
            if (member is INamespaceSymbol child)
            {
                foreach (INamedTypeSymbol type in AllTypes(child))
                    yield return type;
            }
            else if (member is INamedTypeSymbol type)
            {
                yield return type;
                foreach (INamedTypeSymbol nested in AllTypes(type))
                    yield return nested;
            }
        }
    }

    private static bool HasAttribute(ISymbol symbol, INamedTypeSymbol attribute) =>
        symbol.GetAttributes().Any(data => SymbolEqualityComparer.Default.Equals(data.AttributeClass, attribute));

    private static bool HasSecretAnswer(ISymbol symbol) =>
        symbol.GetAttributes().Any(data => data.AttributeClass?.ToDisplayString() == SECRET_ANSWER_ATTRIBUTE);

    private static AuthModel ReadAuth(ISymbol symbol)
    {
        AuthModel auth = AuthModel.NONE;
        foreach (AttributeData attribute in symbol.GetAttributes())
        {
            string? name = attribute.AttributeClass?.ToDisplayString();
            if (name == ALLOW_ANONYMOUS_ATTRIBUTE)
                auth = auth with { IsAnonymous = true };
            else if (name == AUTHORIZE_ATTRIBUTE)
                auth = auth with { IsAuthorized = true, Policy = ReadPolicy(attribute), Roles = ReadNamed(attribute, "Roles") };
        }

        return auth;
    }

    private static string? ReadPolicy(AttributeData attribute) =>
        attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is string policy ? policy : ReadNamed(attribute, "Policy");

    private static string? ReadNamed(AttributeData attribute, string name) =>
        attribute.NamedArguments.FirstOrDefault(argument => argument.Key == name).Value.Value as string;

    private static string TrimInterfacePrefix(string name) =>
        name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) ? name.Substring(1) : name;

    private static string TrimAsyncSuffix(string name) =>
        name.Length > ASYNC_SUFFIX.Length && name.EndsWith(ASYNC_SUFFIX, StringComparison.Ordinal)
            ? name.Substring(0, name.Length - ASYNC_SUFFIX.Length)
            : name;
}

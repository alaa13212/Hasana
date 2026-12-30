using Microsoft.CodeAnalysis;

namespace Hasana.Analyzers;

/// <summary>The diagnostics that report breaches of CODE_STANDARDS.md.</summary>
internal static class Descriptors
{
    private const string CATEGORY = "Hasana.CodeStandards";

    public static readonly DiagnosticDescriptor STATEMENT_COMMENT = Create("HSN0001", "Comment the member, not a statement inside it");
    public static readonly DiagnosticDescriptor LONG_COMMENT = Create("HSN0002", "Shorten this comment to at most {0} lines of text");
    public static readonly DiagnosticDescriptor PONYTAIL_COMMENT = Create("HSN0003", "Remove this ponytail comment");
    public static readonly DiagnosticDescriptor HANDWRITTEN_PARTIAL = Create("HSN0004", "Remove 'partial' from '{0}': no source generator writes another part of it");
    public static readonly DiagnosticDescriptor FILE_NAME = Create("HSN0005", "Name this file '{0}.cs' after its first type");
    public static readonly DiagnosticDescriptor MEMBER_ORDER = Create("HSN0006", "Move this member: {0} come before {1}");
    public static readonly DiagnosticDescriptor BOOLEAN_NAME = Create("HSN0007", "Start the Boolean name '{0}' with is, has, can, should or did");
    public static readonly DiagnosticDescriptor ABSTRACT_NAME = Create("HSN0008", "End the abstract class name '{0}' with Base");
    public static readonly DiagnosticDescriptor PARAMETER_OBJECT = Create("HSN0009", "Pass one parameter object to '{0}' instead of {1} data parameters");
    public static readonly DiagnosticDescriptor STATIC_EVENT = Create("HSN0010", "Make the event '{0}' an instance event");
    public static readonly DiagnosticDescriptor ANONYMOUS_HANDLER = Create("HSN0011", "Subscribe to '{0}' with a named method");
    public static readonly DiagnosticDescriptor ASSEMBLY_MARKER = CreateCompilationEnd("HSN0012", "Add the type '{0}.AssemblyMarker'");
    public static readonly DiagnosticDescriptor REGISTRATION_FILE = Create("HSN0013", "Move '{0}' to DependencyInjection/ServiceCollectionExtensions.cs");
    public static readonly DiagnosticDescriptor HELPER_FOLDER = Create("HSN0014", "Move the extension method '{0}' to an Extensions/ folder");
    public static readonly DiagnosticDescriptor MULTILINE_BODY = Create("HSN0015", "Wrap this body in braces: it spans more than one line");
    public static readonly DiagnosticDescriptor REPEATED_BODY = CreateCompilationEnd("HSN0016", "Make '{0}' one generic method: its overloads for {1} repeat the same body");
    public static readonly DiagnosticDescriptor ENTITY_LAYER = Create("HSN0017", "Move the entity '{0}' to Hasana.Domain");
    public static readonly DiagnosticDescriptor CONFIGURATION_LAYER = Create("HSN0018", "Move the entity configuration '{0}' to Hasana.Infrastructure");
    public static readonly DiagnosticDescriptor SERVICE_INTERFACE = Create("HSN0019", "Register the service '{0}' behind an interface declared in {1}");
    public static readonly DiagnosticDescriptor CONCRETE_DEPENDENCY = CreateCompilationEnd("HSN0020", "Take an interface instead of the class '{0}' in '{1}'");
    public static readonly DiagnosticDescriptor WORK_SAVE = CreateCompilationEnd("HSN0021", "Change tasks and projects through IWorkChanges: '{0}' saves a change to one itself");
    public static readonly DiagnosticDescriptor WORK_BULK_CHANGE = Create("HSN0022", "Change tasks and projects in bulk through IWorkChanges");
    public static readonly DiagnosticDescriptor RESULT_BUILT_INLINE = Create("HSN0023", "Build or copy '{0}' only in its own file, through one of its factories");
    public static readonly DiagnosticDescriptor NAME_NOT_ISOLATED = Create("HSN0024", "Isolate the text '{0}': show it with WithUserText, or call Isolated() on it in plain text");
    public static readonly DiagnosticDescriptor HIDDEN_NAME = Create("HSN0025", "Rename '{0}': it hides {1} of the same name");
    public static readonly DiagnosticDescriptor DEFAULT_ARGUMENT = Create("HSN0026", "Leave out the argument for '{0}': it is the parameter's default");
    public static readonly DiagnosticDescriptor REDUNDANT_BRACES = Create("HSN0027", "Remove these braces: the body is one statement on one line");
    public static readonly DiagnosticDescriptor DATE_CULTURE = Create("HSN0028", "Pass a culture to '{0}.{1}'");
    public static readonly DiagnosticDescriptor STATIC_IN_GENERIC = Create("HSN0029", "Move the static field '{0}' out of the generic type: each type argument gets its own copy");
    public static readonly DiagnosticDescriptor UNUSED_RAZOR_USING = CreateCompilationEnd("HSN0030", "Remove '@{0}': the component does not use it");
    public static readonly DiagnosticDescriptor REGION = Create("HSN0031", "Remove this #region: split the class into smaller types instead");
    public static readonly DiagnosticDescriptor TOOL_OUTSIDE_SETS = Create("HSN0032", "Declare the tool '{0}' with [AgentTool] on an interface of IAgentToolSets, which gives it to the MCP server and the CLI alike");
    public static readonly DiagnosticDescriptor UNMARKED_TOOL = Create("HSN0033", "Mark '{0}' with [AgentTool] and [Description]: every method of a tool set is a tool of the MCP server and a command of the CLI");
    public static readonly DiagnosticDescriptor CLI_REQUEST = Create("HSN0034", "Do not use '{0}' here: the CLI reaches Hasana only by calling an AgentTool, which the MCP server has too");
    public static readonly DiagnosticDescriptor EVENT_NOT_AWAITED = Create("HSN0035", "Await this event of the page: write 'await element.{0}()', or keep its task and await it later");

    private static DiagnosticDescriptor Create(string id, string message) =>
        new(id, message, message, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static DiagnosticDescriptor CreateCompilationEnd(string id, string message) =>
        new(id, message, message, CATEGORY, DiagnosticSeverity.Warning, isEnabledByDefault: true, customTags: WellKnownDiagnosticTags.CompilationEnd);
}

using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Hasana.Application.Agents.Tools;
using ModelContextProtocol;

namespace Hasana.Cli.Commands;

/// <summary>The command of one tool, whose options are the tool's arguments and the properties of those that are objects.</summary>
internal sealed class ToolCommand
{
    private const string OPTION_PREFIX = "--";

    private readonly IReadOnlyList<CommandOption> _options;

    public AgentTool Tool { get; }

    /// <summary>The tool's name with hyphens, such as <c>get-task</c>.</summary>
    public string Name { get; }

    /// <summary>How to write the command, what its tool does and each option.</summary>
    public string Help
    {
        get
        {
            string required = string.Concat(_options.Where(option => option.IsRequired).Select(option => $" <{option.Name}>"));
            StringBuilder text = new($"Usage: hasana {Name}{required}{(_options.Count > 0 ? " [options]" : string.Empty)}\n\n{Tool.Title}\n\n{Tool.Description.TrimEnd()}\n");
            if (_options.Count > 0)
                text.Append("\nOptions:\n");
            foreach (CommandOption option in _options)
                text.Append("  ").Append(option.Usage).Append("\n      ").Append(option.Description).Append('\n');

            if (_options.Count > 0)
                text.Append("\nAn argument the text names, such as taskId, is the option --task-id. Write @<path> for a text or JSON value to read it from a file, @- to read it from the input, and @@ for a text that starts with @.");
            return text.ToString().TrimEnd();
        }
    }

    public ToolCommand(AgentTool tool)
    {
        Tool = tool;
        Name = tool.Name.Replace('_', '-');
        _options = [.. tool.Arguments.SelectMany(OptionsOf)];
    }

    /// <summary>The arguments of the tool that <paramref name="args" /> give, reading <c>@-</c> from <paramref name="input" />.</summary>
    public JsonObject Read(string[] args, TextReader input)
    {
        ILookup<CommandOption, string> given = Collect(args).ToLookup(value => value.Option, value => value.Text);
        if (_options.FirstOrDefault(option => option.IsRequired && !given.Contains(option)) is { } missing)
            throw Misused($"Give --{missing.Name}.");
        if (given.FirstOrDefault(values => !values.Key.IsList && values.Count() > 1) is { } repeated)
            throw Misused($"Give --{repeated.Key.Name} once.");

        JsonObject arguments = [];
        foreach (ParameterInfo parameter in Tool.Arguments.Where(parameter => !parameter.HasDefaultValue && IsSpread(parameter)))
            arguments[parameter.Name!] = new JsonObject();

        foreach (IGrouping<CommandOption, string> values in given)
            values.Key.Set(arguments, values.Key.Read([.. values], input));

        return arguments;
    }

    private static bool IsSpread(ParameterInfo parameter) => OptionValue.IsObject(parameter.ParameterType);

    private static IEnumerable<CommandOption> OptionsOf(ParameterInfo parameter) => IsSpread(parameter)
        ? McpJsonUtilities.DefaultOptions.GetTypeInfo(parameter.ParameterType).Properties
            .Where(property => property.Set is not null || property.AssociatedParameter is not null)
            .Select(property => CommandOption.Of(parameter, property))
        : [CommandOption.Of(parameter)];

    /// <summary>The values given, each to its option; values without an option go to the required ones, in order, and those left over to the last of these when it is repeatable.</summary>
    private List<(CommandOption Option, string Text)> Collect(string[] args)
    {
        List<(CommandOption Option, string Text)> given = [];
        List<string> bare = [];
        for (int index = 0; index < args.Length; index++)
        {
            if (!args[index].StartsWith(OPTION_PREFIX, StringComparison.Ordinal))
            {
                bare.Add(args[index]);
                continue;
            }

            string[] parts = args[index][OPTION_PREFIX.Length..].Split('=', 2);
            CommandOption option = _options.FirstOrDefault(candidate => candidate.Name == parts[0]) ?? throw Misused($"There is no option --{parts[0]}.");
            string? next = index + 1 < args.Length ? args[index + 1] : null;
            if (parts.Length == 2)
                given.Add((option, parts[1]));
            else if (option.IsSwitch && next is not ("true" or "false"))
                given.Add((option, "true"));
            else if (next is null || next.StartsWith(OPTION_PREFIX, StringComparison.Ordinal))
                throw Misused($"Give --{option.Name} a value; write one that starts with -- as --{option.Name}=<value>.");
            else
                given.Add((option, args[++index]));
        }

        CommandOption[] open = [.. _options.Where(option => option.IsRequired && given.All(value => value.Option != option))];
        for (int index = 0; index < bare.Count; index++)
        {
            CommandOption? option = index < open.Length ? open[index] : open is [.., { IsList: true } last] ? last : null;
            given.Add((option ?? throw Misused($"'{bare[index]}' belongs to no option."), bare[index]));
        }

        return given;
    }

    private CliException Misused(string message) => new($"{message} Read about the command with: hasana help {Name}", CliException.MISUSED);
}

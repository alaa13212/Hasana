// Fails on a property accessor that no code of the solution calls, and on a positional record property nothing reads:
// ReSharper's UnusedAutoPropertyAccessor and NotAccessedPositionalProperty, which analyzers cannot find because they see
// one project at a time. ReSharper's comments switch a report off. It reads the built assemblies, tests included, so
// build Hasana.slnx first. Run: dotnet run scripts/unused-accessors.cs

#:property RunAnalyzers=false

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

const string ACCESSOR = "UnusedAutoPropertyAccessor";
const int FIELD_ADDRESS = 0x7C;
const int STORE_FIELD = 0x7D;
const int STORE_STATIC_FIELD = 0x80;
const string POSITIONAL = "NotAccessedPositionalProperty";

Dictionary<int, OperandType> operands = typeof(OpCodes).GetFields()
    .Select(field => (OpCode)field.GetValue(null)!)
    .ToDictionary(code => (int)(ushort)code.Value, code => code.OperandType);
List<BuiltAssembly> assemblies = [];
foreach (string project in Directory.GetDirectories("src").Concat(Directory.GetDirectories("tests")))
{
    string path = Path.Combine(project, "bin", "Debug", "net11.0", Path.GetFileName(project) + ".dll");
    if (File.Exists(path))
        assemblies.Add(new BuiltAssembly(path));
    else if (!project.EndsWith("Analyzers") && !project.EndsWith("Generator"))
        throw new FileNotFoundException("Build the whole solution first.", path);
}

HashSet<string> called = [];
HashSet<string> entities = [];
HashSet<string> named = [.. new[] { "src", "tests" }
    .SelectMany(folder => Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories))
    .Where(file => (file.EndsWith(".cs") || file.EndsWith(".razor")) && !Regex.IsMatch(file, @"[\\/](obj|bin|node_modules)[\\/]"))
    .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\bnameof\((?:\w+\.)*?(?:(\w+)\.)?(\w+)\)")
        .Select(match => $"{(match.Groups[1].Success ? match.Groups[1].Value : Path.GetFileName(file).Split('.')[0])}.{match.Groups[2].Value}"))];
foreach (BuiltAssembly assembly in assemblies)
    ReadCalls(assembly);

List<string> findings = [];
Dictionary<string, string[]> sources = [];
foreach (BuiltAssembly assembly in assemblies)
    foreach (TypeDefinitionHandle type in assembly.Metadata.TypeDefinitions)
        CheckProperties(assembly, type);

foreach (string finding in findings.Distinct().Order(StringComparer.Ordinal))
    Console.WriteLine(finding);
return findings.Count == 0 ? 0 : 1;

void ReadCalls(BuiltAssembly assembly)
{
    MetadataReader metadata = assembly.Metadata;
    foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
    {
        MethodDefinition method = metadata.GetMethodDefinition(handle);
        if (method.RelativeVirtualAddress == 0)
            continue;

        string owner = TypeName(metadata, method.GetDeclaringType());
        string methodName = metadata.GetString(method.Name);
        bool isGenerated = IsMarked(metadata, method.GetCustomAttributes(), "CompilerGeneratedAttribute");
        bool isOfRecord = isGenerated && methodName is "PrintMembers" or "Deconstruct";
        bool isInitializer = !isGenerated && methodName is ".ctor" or ".cctor";
        BlobReader code = assembly.File.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
        while (code.RemainingBytes > 0)
        {
            int value = code.ReadByte();
            if (value == 0xFE)
                value = value << 8 | code.ReadByte();
            OperandType operand = operands[value];
            if (operand is not (OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineField))
            {
                Skip(ref code, operand);
                continue;
            }

            if (Called(metadata, MetadataTokens.EntityHandle(code.ReadInt32())) is not var (type, name))
                continue;
            if (operand == OperandType.InlineField)
            {
                if (isInitializer && value is FIELD_ADDRESS or STORE_FIELD or STORE_STATIC_FIELD)
                    called.Add($"{type}.{name}");
            }
            else if (!isOfRecord || type != owner)
            {
                called.Add($"{type}.{name}");
            }
        }
    }

    foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
        foreach (PropertyDefinitionHandle property in metadata.GetTypeDefinition(handle).GetProperties())
        {
            BlobReader signature = metadata.GetBlobReader(metadata.GetPropertyDefinition(property).Signature);
            signature.ReadByte();
            signature.ReadCompressedInteger();
            // DbSet<TEntity>: a generic instance of a class with one argument, a class.
            if (signature.ReadByte() != 0x15 || signature.ReadByte() != 0x12)
                continue;
            if (Name(metadata, signature.ReadTypeHandle()) != "Microsoft.EntityFrameworkCore.DbSet`1")
                continue;
            signature.ReadCompressedInteger();
            signature.ReadByte();
            entities.Add(Name(metadata, signature.ReadTypeHandle())!);
        }
}

void Skip(ref BlobReader code, OperandType operand)
{
    int size = operand switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => code.ReadInt32() * 4,
        _ => 4,
    };
    code.Offset += size;
}

(string Type, string Name)? Called(MetadataReader metadata, EntityHandle handle)
{
    if (handle.Kind == HandleKind.MethodSpecification)
        handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
    if (handle.Kind == HandleKind.MethodDefinition)
    {
        MethodDefinition method = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
        return (TypeName(metadata, method.GetDeclaringType()), metadata.GetString(method.Name));
    }
    if (handle.Kind == HandleKind.FieldDefinition)
    {
        FieldDefinition field = metadata.GetFieldDefinition((FieldDefinitionHandle)handle);
        return (TypeName(metadata, field.GetDeclaringType()), metadata.GetString(field.Name));
    }
    if (handle.Kind != HandleKind.MemberReference)
        return null;
    MemberReference member = metadata.GetMemberReference((MemberReferenceHandle)handle);
    return Name(metadata, member.Parent) is { } type ? (type, metadata.GetString(member.Name)) : null;
}

string? Name(MetadataReader metadata, EntityHandle handle)
{
    switch (handle.Kind)
    {
        case HandleKind.TypeDefinition:
            return TypeName(metadata, (TypeDefinitionHandle)handle);
        case HandleKind.TypeReference:
            TypeReference reference = metadata.GetTypeReference((TypeReferenceHandle)handle);
            string name = metadata.GetString(reference.Name);
            if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
                return $"{Name(metadata, reference.ResolutionScope)}+{name}";
            return $"{metadata.GetString(reference.Namespace)}.{name}";
        case HandleKind.TypeSpecification:
            BlobReader signature = metadata.GetBlobReader(metadata.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
            if (signature.ReadByte() != 0x15)
                return null;
            signature.ReadByte();
            return Name(metadata, signature.ReadTypeHandle());
        default:
            return null;
    }
}

string TypeName(MetadataReader metadata, TypeDefinitionHandle handle)
{
    TypeDefinition type = metadata.GetTypeDefinition(handle);
    string name = metadata.GetString(type.Name);
    return type.GetDeclaringType() is { IsNil: false } outer
        ? $"{TypeName(metadata, outer)}+{name}"
        : $"{metadata.GetString(type.Namespace)}.{name}";
}

bool IsMarked(MetadataReader metadata, CustomAttributeHandleCollection attributes, params string[] names) =>
    attributes.Any(handle =>
    {
        EntityHandle constructor = metadata.GetCustomAttribute(handle).Constructor;
        return Called(metadata, constructor) is var (type, _) && names.Contains(type[(type.LastIndexOf('.') + 1)..]);
    });

void CheckProperties(BuiltAssembly assembly, TypeDefinitionHandle handle)
{
    MetadataReader metadata = assembly.Metadata;
    TypeDefinition type = metadata.GetTypeDefinition(handle);
    string typeName = TypeName(metadata, handle);
    HashSet<string> fields = [.. type.GetFields().Select(field => metadata.GetString(metadata.GetFieldDefinition(field).Name))];
    bool isEntity = entities.Contains(typeName);
    bool isDeconstructed = called.Contains($"{typeName}.Deconstruct");
    foreach (PropertyDefinitionHandle propertyHandle in type.GetProperties())
    {
        PropertyDefinition property = metadata.GetPropertyDefinition(propertyHandle);
        string name = metadata.GetString(property.Name);
        PropertyAccessors accessors = property.GetAccessors();
        if (!fields.Contains($"<{name}>k__BackingField") || accessors.Getter.IsNil)
            continue;
        MethodDefinition getter = metadata.GetMethodDefinition(accessors.Getter);
        if (getter.Attributes.HasFlag(MethodAttributes.Virtual) || IsMarked(metadata, property.GetCustomAttributes(),
                "ParameterAttribute", "CascadingParameterAttribute", "InjectAttribute", "PersistentStateAttribute",
                "SupplyParameterFromQueryAttribute", "SupplyParameterFromFormAttribute"))
            continue;

        bool isRead = called.Contains($"{typeName}.get_{name}");
        bool isWritten = called.Contains($"{typeName}.set_{name}");
        bool isInitialized = called.Contains($"{typeName}.<{name}>k__BackingField");
        string simpleName = Regex.Replace(typeName, @"^.*[.+]|`\d+$", string.Empty);
        if (named.Contains($"{simpleName}.{name}") || Place(assembly, accessors.Getter) is not var (path, line, isPositional))
            continue;
        if (isPositional)
        {
            if (!isRead && !isDeconstructed)
                Report(path, line, POSITIONAL, $"Positional property '{typeName}.{name}' is never read");
        }
        else if (!isEntity && !accessors.Setter.IsNil && (isRead ? !isWritten && !isInitialized && !typeName.Contains("Attribute") : isWritten))
            Report(path, line, ACCESSOR, $"Accessor '{typeName}.{name}.{(isRead ? "set" : "get")}' is never used");
    }
}

(string Path, int Line, bool IsPositional)? Place(BuiltAssembly assembly, MethodDefinitionHandle accessor)
{
    MethodDebugInformation debug = assembly.Symbols.GetMethodDebugInformation(accessor);
    if (debug.Document.IsNil)
        return null;
    SequencePoint point = debug.GetSequencePoints().First(point => !point.IsHidden);
    string path = assembly.Symbols.GetString(assembly.Symbols.GetDocument(debug.Document).Name);
    path = Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/');
    if (path.EndsWith(".g.cs") || path.StartsWith("..") || path.Contains("/obj/"))
        return null;
    string text = Source(path)[point.StartLine - 1][(point.StartColumn - 1)..];
    return (path, point.StartLine, !Regex.IsMatch(text, @"^(\w+ )*get\b"));
}

string[] Source(string path)
{
    if (!sources.TryGetValue(path, out string[]? lines))
        sources[path] = lines = File.ReadAllLines(path);
    return lines;
}

void Report(string path, int line, string rule, string message)
{
    string[] lines = Source(path);
    Regex off = new($@"ReSharper disable (?!once).*\b{rule}\b");
    Regex offOnce = new($@"ReSharper disable once .*\b{rule}\b");
    if (lines.Take(line).Any(off.IsMatch) || lines.Take(line - 1).Reverse().TakeWhile(above => !Regex.IsMatch(above, @"^\s*$|[;{}]\s*$")).Any(offOnce.IsMatch))
        return;
    findings.Add($"{path}:{line} {message} [{rule}]");
}

internal sealed class BuiltAssembly
{
    public PEReader File { get; }
    public MetadataReader Metadata { get; }
    public MetadataReader Symbols { get; }

    public BuiltAssembly(string path)
    {
        File = new PEReader(ImmutableArray.Create(System.IO.File.ReadAllBytes(path)));
        Metadata = File.GetMetadataReader();
        Symbols = MetadataReaderProvider.FromPortablePdbStream(System.IO.File.OpenRead(Path.ChangeExtension(path, ".pdb"))).GetMetadataReader();
    }
}

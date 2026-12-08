namespace Hasana.RemoteService;

/// <summary>
///     Written by the generator, one per <see cref="RemoteServiceAttribute" /> interface, so a server assembly finds
///     the services it hosts from assembly attributes instead of scanning every referenced type.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class RemoteServiceManifestAttribute(Type interfaceType) : Attribute
{
    public Type InterfaceType { get; } = interfaceType;
}

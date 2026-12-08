namespace Hasana.RemoteService.Generator.Models;

/// <param name="Fqn">The interface's fully qualified name.</param>
/// <param name="ProxyName">The generated proxy's class name.</param>
internal sealed record ServiceModel(string Fqn, string ProxyName, IReadOnlyList<MethodModel> Methods);

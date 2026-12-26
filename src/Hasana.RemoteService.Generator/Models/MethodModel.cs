namespace Hasana.RemoteService.Generator.Models;

/// <param name="ResultFqn">The <c>Task&lt;T&gt;</c> result type, or null for a plain <c>Task</c>.</param>
/// <param name="HasSecretAnswer">Whether the method, or its interface, is marked <c>[SecretAnswer]</c>.</param>
/// <param name="Route">The route under the API prefix: <c>{Interface without I}/{Method without Async}</c>.</param>
internal sealed record MethodModel(
    string Name,
    string ReturnFqn,
    string? ResultFqn,
    IReadOnlyList<ParameterModel> Parameters,
    AuthModel Auth,
    bool HasSecretAnswer,
    string Route);

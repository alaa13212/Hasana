namespace Hasana.RemoteService;

/// <summary>
///     Marks a remote method, or every method of a <see cref="RemoteServiceAttribute" /> interface, whose answer carries a secret, such as a sign-in
///     link or a one-time code. The server never compresses that answer.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Interface, Inherited = false)]
public sealed class SecretAnswerAttribute : Attribute;

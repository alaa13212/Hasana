namespace Hasana.Infrastructure.Network;

/// <summary>An address is not an https one of a host on the public internet, or redirects to one that is not, or redirects too often.</summary>
internal sealed class AddressNotPublicException(string message) : IOException(message);

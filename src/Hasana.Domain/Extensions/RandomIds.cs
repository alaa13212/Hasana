using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Hasana.Domain.Extensions;

/// <summary>Ids that tell nothing about when a row was made or how it compares with another.</summary>
public static class RandomIds
{
    /// <summary>The bits of an id, all of which a JSON number carries exactly.</summary>
    private const int ID_BITS = 53;

    /// <summary>A new random id, zero or above.</summary>
    public static long Create() => (long)(BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(sizeof(ulong))) >> (sizeof(ulong) * 8 - ID_BITS));
}

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Hasana.Domain.Extensions;

/// <summary>Random ids for rows.</summary>
public static class RandomIds
{
    /// <summary>The number of random bits in an id.</summary>
    private const int ID_BITS = 53;

    /// <summary>A new random id, zero or above.</summary>
    public static long Create() => (long)(BinaryPrimitives.ReadUInt64LittleEndian(RandomNumberGenerator.GetBytes(sizeof(ulong))) >> (sizeof(ulong) * 8 - ID_BITS));
}

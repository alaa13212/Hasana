namespace Hasana.Domain.Extensions;

/// <summary>Base32 text as RFC 4648 writes it, the form authenticator apps take a secret in.</summary>
public static class Base32
{
    private const string ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private const int BITS_PER_CHARACTER = 5;

    private const int BITS_PER_BYTE = 8;

    private const char PADDING = '=';

    /// <summary><paramref name="bytes" /> as upper-case Base32 without padding.</summary>
    public static string Encode(ReadOnlySpan<byte> bytes)
    {
        System.Text.StringBuilder text = new();
        int buffer = 0;
        int bits = 0;
        foreach (byte value in bytes)
        {
            buffer = (buffer << BITS_PER_BYTE) | value;
            bits += BITS_PER_BYTE;
            while (bits >= BITS_PER_CHARACTER)
            {
                bits -= BITS_PER_CHARACTER;
                text.Append(ALPHABET[(buffer >> bits) & (ALPHABET.Length - 1)]);
            }
        }

        if (bits > 0)
            text.Append(ALPHABET[(buffer << (BITS_PER_CHARACTER - bits)) & (ALPHABET.Length - 1)]);

        return text.ToString();
    }

    /// <summary>The bytes <paramref name="text" /> spells, ignoring case, spaces and padding; null when it holds any other character.</summary>
    public static byte[]? TryDecode(string text)
    {
        List<byte> bytes = new();
        int buffer = 0;
        int bits = 0;
        foreach (char character in text.Where(character => character != ' ' && character != PADDING))
        {
            int value = ALPHABET.IndexOf(char.ToUpperInvariant(character), StringComparison.Ordinal);
            if (value < 0)
                return null;

            buffer = (buffer << BITS_PER_CHARACTER) | value;
            bits += BITS_PER_CHARACTER;
            if (bits < BITS_PER_BYTE)
                continue;

            bits -= BITS_PER_BYTE;
            bytes.Add((byte)(buffer >> bits));
            buffer &= (1 << bits) - 1;
        }

        return bytes.ToArray();
    }
}

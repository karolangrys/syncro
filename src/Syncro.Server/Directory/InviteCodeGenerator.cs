using System.Buffers;
using System.Security.Cryptography;

namespace Syncro.AspNetCore.Directory;

internal static class InviteCodeGenerator
{
    internal const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    internal static readonly SearchValues<char> AlphabetValues = SearchValues.Create(Alphabet);
    internal const int CodeLength = 8;
    private static readonly int Threshold = 256 - (256 % Alphabet.Length);

    public static string Generate()
    {
        Span<char> result = stackalloc char[CodeLength];
        var filled = 0;
        var attempts = 0;
        while (filled < CodeLength)
        {
            if (++attempts > 100)
                throw new InvalidOperationException("InviteCodeGenerator: failed to generate a code after 100 attempts.");

            foreach (var b in RandomNumberGenerator.GetBytes(CodeLength * 2))
            {
                if (b < Threshold)
                {
                    result[filled++] = Alphabet[b % Alphabet.Length];
                    if (filled == CodeLength) break;
                }
            }
        }
        return new string(result);
    }
}

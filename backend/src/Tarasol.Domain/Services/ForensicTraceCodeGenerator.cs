using System.Security.Cryptography;
using System.Text;

namespace Tarasol.Domain.Services;

/// <summary>
/// Generates unambiguous, mobile-camera-legible forensic user attribution codes (BR-14).
/// Uses a 31-character alphabet excluding visually confusing glyphs (0, O, 1, I, L).
/// Format: TR-XXXX-C (e.g., TR-4K8M-7), where C is a weighted mod-31 check digit.
/// </summary>
public static class ForensicTraceCodeGenerator
{
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    public static string GenerateUnique(Guid? deterministicSeed = null, int attempt = 0)
    {
        Span<byte> bytes = stackalloc byte[8];
        if (deterministicSeed.HasValue && deterministicSeed.Value != Guid.Empty)
        {
            var input = $"{deterministicSeed.Value:N}:{attempt}";
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            hash.AsSpan(0, 8).CopyTo(bytes);
        }
        else
        {
            RandomNumberGenerator.Fill(bytes);
        }

        Span<char> body = stackalloc char[4];
        Span<byte> single = stackalloc byte[1];
        var sum = 0;
        var limit = (256 / Alphabet.Length) * Alphabet.Length; // 248: eliminates modulo bias (M4-S13)
        var byteCursor = 0;
        for (var i = 0; i < 4; i++)
        {
            byte candidate;
            if (deterministicSeed.HasValue && deterministicSeed.Value != Guid.Empty)
            {
                while (true)
                {
                    if (byteCursor >= bytes.Length)
                    {
                        var rehash = SHA256.HashData(Encoding.UTF8.GetBytes($"{deterministicSeed.Value:N}:{attempt}:{byteCursor}"));
                        rehash.AsSpan(0, 8).CopyTo(bytes);
                        byteCursor = 0;
                    }
                    candidate = bytes[byteCursor++];
                    if (candidate < limit) break;
                }
            }
            else
            {
                do
                {
                    RandomNumberGenerator.Fill(single);
                    candidate = single[0];
                } while (candidate >= limit);
            }

            var idx = candidate % Alphabet.Length;
            body[i] = Alphabet[idx];
            sum += idx * (i + 2);
        }

        var checkChar = Alphabet[sum % Alphabet.Length];
        return $"TR-{new string(body)}-{checkChar}";
    }

    public static bool IsValidFormat(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        var s = code.Trim().ToUpperInvariant();
        if (s.Length != 9 || !s.StartsWith("TR-", StringComparison.Ordinal) || s[7] != '-')
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 4; i++)
        {
            var idx = Alphabet.IndexOf(s[3 + i]);
            if (idx < 0) return false;
            sum += idx * (i + 2);
        }

        return Alphabet[sum % Alphabet.Length] == s[8];
    }
}

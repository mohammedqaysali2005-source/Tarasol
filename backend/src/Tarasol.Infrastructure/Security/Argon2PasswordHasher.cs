using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Infrastructure.Security;

public sealed class Argon2PasswordHasher : IPasswordHasher
{
    private const int MemorySizeKb = 65536; // 64 MB
    private const int Iterations = 3;
    private const int DegreeOfParallelism = 2;
    private const int SaltLengthBytes = 32;
    private const int HashLengthBytes = 32;

    public (string Hash, byte[] Salt) HashPassword(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltLengthBytes);
        var hashBytes = ComputeArgon2id(password, salt);
        return ($"argon2id$m={MemorySizeKb},t={Iterations},p={DegreeOfParallelism}${Convert.ToBase64String(hashBytes)}", salt);
    }

    public bool VerifyPassword(string password, string storedHash, byte[] storedSalt)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrWhiteSpace(storedHash) || storedSalt.Length == 0)
        {
            return false;
        }

        var parts = storedHash.Split('$');
        if (parts.Length != 3 || !string.Equals(parts[0], "argon2id", StringComparison.Ordinal))
        {
            return false;
        }

        var memKb = MemorySizeKb;
        var iter = Iterations;
        var deg = DegreeOfParallelism;
        foreach (var kv in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (kv.StartsWith("m=", StringComparison.Ordinal) && int.TryParse(kv[2..], out var pm) && pm > 0) memKb = pm;
            else if (kv.StartsWith("t=", StringComparison.Ordinal) && int.TryParse(kv[2..], out var pt) && pt > 0) iter = pt;
            else if (kv.StartsWith("p=", StringComparison.Ordinal) && int.TryParse(kv[2..], out var pp) && pp > 0) deg = pp;
        }

        byte[] expectedBytes;
        try
        {
            expectedBytes = Convert.FromBase64String(parts[2]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actualBytes = ComputeArgon2id(password, storedSalt, memKb, iter, deg);
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    private static byte[] ComputeArgon2id(string password, byte[] salt, int memorySizeKb = MemorySizeKb, int iterations = Iterations, int parallelism = DegreeOfParallelism)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memorySizeKb,
            Iterations = iterations,
            DegreeOfParallelism = parallelism
        };

        return argon2.GetBytes(HashLengthBytes);
    }
}

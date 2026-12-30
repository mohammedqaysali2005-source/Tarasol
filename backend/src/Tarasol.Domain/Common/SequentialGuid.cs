using System.Security.Cryptography;

namespace Tarasol.Domain.Common;

/// <summary>
/// مولّد معرّفات GUID متسلسلة متوافقة مع ترتيب فهارس SQL Server (SequentialAtEnd) لمنع تجزئة الفهارس وضمان توفّر المعرّف قبل الحفظ.
/// </summary>
public static class SequentialGuid
{
    public static Guid New()
    {
        Span<byte> randomBytes = stackalloc byte[10];
        RandomNumberGenerator.Fill(randomBytes);

        var timestamp = DateTimeOffset.UtcNow.UtcTicks / 10000L;
        Span<byte> guidBytes = stackalloc byte[16];

        // Bytes 0..9: random
        randomBytes.CopyTo(guidBytes);

        // Bytes 10..15: 48-bit big-endian millisecond timestamp at the end (SQL Server uniqueidentifier sorts bytes 10..15 first!)
        guidBytes[10] = (byte)(timestamp >> 40);
        guidBytes[11] = (byte)(timestamp >> 32);
        guidBytes[12] = (byte)(timestamp >> 24);
        guidBytes[13] = (byte)(timestamp >> 16);
        guidBytes[14] = (byte)(timestamp >> 8);
        guidBytes[15] = (byte)timestamp;

        return new Guid(guidBytes);
    }
}

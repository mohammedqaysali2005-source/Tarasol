using System.Globalization;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;

namespace Tarasol.Domain.ValueObjects;

public readonly record struct RegistryNumber
{
    public CorrespondenceDirection Direction { get; }
    public short HijriYear { get; }
    public int Sequence { get; }
    public string Value { get; }

    public bool IsSecretScope { get; }

    public RegistryNumber(CorrespondenceDirection direction, short hijriYear, int sequence, bool isSecretScope = false)
    {
        if (hijriYear is < 1400 or > 1600)
        {
            throw new DomainRuleException("BR-REG-YEAR", "السنة الهجرية لرقم القيد غير صالحة.");
        }

        if (sequence <= 0)
        {
            throw new DomainRuleException("BR-REG-SEQ", "الرقم المتسلسل للقيد يجب أن يكون أكبر من صفر.");
        }

        Direction = direction;
        HijriYear = hijriYear;
        Sequence = sequence;
        IsSecretScope = isSecretScope;
        Value = Format(direction, hijriYear, sequence, isSecretScope);
    }

    public static string GetPrefix(CorrespondenceDirection direction) => direction switch
    {
        CorrespondenceDirection.Inbound => "IN",
        CorrespondenceDirection.Outbound => "OUT",
        CorrespondenceDirection.Internal => "MEM",
        _ => throw new DomainRuleException("BR-REG-DIR", "نوع المراسلة غير مدعوم.")
    };

    public static string Format(CorrespondenceDirection direction, short hijriYear, int sequence, bool isSecretScope = false)
        => isSecretScope
            ? string.Create(CultureInfo.InvariantCulture, $"{GetPrefix(direction)}-{hijriYear:D4}-SEC-{sequence:D5}")
            : string.Create(CultureInfo.InvariantCulture, $"{GetPrefix(direction)}-{hijriYear:D4}-{sequence:D5}");

    public static RegistryNumber Parse(string input)
    {
        if (!TryParse(input, out var parsed))
        {
            throw new DomainRuleException("BR-REG-PARSE", $"رقم القيد غير صالح: {input}");
        }

        return parsed;
    }

    public static bool TryParse(string? input, out RegistryNumber result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var parts = input.Trim().ToUpperInvariant().Split('-');
        if (parts.Length is not (3 or 4))
        {
            return false;
        }

        var isSecretScope = parts.Length == 4;
        if (isSecretScope && parts[2] != "SEC")
        {
            return false;
        }

        CorrespondenceDirection? dir = parts[0] switch
        {
            "IN" => CorrespondenceDirection.Inbound,
            "OUT" => CorrespondenceDirection.Outbound,
            "MEM" => CorrespondenceDirection.Internal,
            _ => null
        };

        var seqPart = isSecretScope ? parts[3] : parts[2];
        if (!dir.HasValue ||
            !short.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) ||
            !int.TryParse(seqPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seq) ||
            year is < 1400 or > 1600 ||
            seq <= 0)
        {
            return false;
        }

        result = new RegistryNumber(dir.Value, year, seq, isSecretScope);
        return true;
    }

    public override string ToString() => Value;
}

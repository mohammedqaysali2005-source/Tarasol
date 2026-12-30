using System.Text;

namespace Tarasol.Domain.Common;

/// <summary>
/// موحّد النصوص العربية: يزيل التشكيل والتطويل ويوحّد الهمزات والألف المقصورة والتاء المربوطة لأغراض الفهرسة والبحث.
/// </summary>
public static class ArabicTextNormalizer
{
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var trimmed = input.Trim();
        var sb = new StringBuilder(trimmed.Length);
        var lastWasSpace = false;

        foreach (var ch in trimmed)
        {
            // حذف التطويل وحركات التشكيل وعلامات الوقف القرآنية
            if (ch == '\u0640' ||
                (ch >= '\u064B' && ch <= '\u065F') ||
                ch == '\u0670' ||
                (ch >= '\u06D6' && ch <= '\u06ED'))
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!lastWasSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    lastWasSpace = true;
                }
                continue;
            }

            lastWasSpace = false;

            var mapped = ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                'ؤ' => 'و',
                'ئ' => 'ي',
                _ => char.ToLowerInvariant(ch)
            };

            sb.Append(mapped);
        }

        return sb.ToString().Trim();
    }
}

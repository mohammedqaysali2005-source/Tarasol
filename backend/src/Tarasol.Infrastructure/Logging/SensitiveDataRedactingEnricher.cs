using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Compact;

namespace Tarasol.Infrastructure.Logging;

/// <summary>
/// ينقّح خصائص التسجيل الأمنية ويمنع تسريب كلمات المرور والتوكنات ومفاتيح التوقيع ومحتوى الملفات في السجلات.
/// </summary>
public sealed partial class SensitiveDataRedactingEnricher : ILogEventEnricher
{
    private static readonly string[] SensitiveKeys =
    [
        "password", "passwordhash", "passwordsalt", "initialpassword", "temporarypassword",
        "signingpin", "pin", "pinhash", "pinsalt", "temporarysigningpin", "currentpin", "newpin",
        "token", "accesstoken", "access_token", "refreshtoken", "jwt", "cookie",
        "authorization", "secret", "clientsecret", "qrhmacsecret",
        "privatekey", "encryptedprivatekey", "encryptedprivatekeyblob", "pfx",
        "apikey", "connectionstring", "signingkey", "masterkey", "signaturehmac",
        "filecontent", "body", "rawbytes"
    ];

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        foreach (var key in logEvent.Properties.Keys.ToArray())
        {
            if (IsSensitiveKey(key))
            {
                logEvent.AddOrUpdateProperty(propertyFactory.CreateProperty(key, "[REDACTED]"));
                continue;
            }

            var original = logEvent.Properties[key];
            var sanitized = SanitizeValue(original);
            if (!ReferenceEquals(sanitized, original))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(key, sanitized));
            }
        }
    }

    internal static bool IsSensitiveKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return false;
        var lower = key.ToLowerInvariant();
        if (lower == "pin") return true;
        return SensitiveKeys.Any(s => s == "pin"
            ? lower.EndsWith("pin", StringComparison.Ordinal) || lower.Contains("signingpin", StringComparison.Ordinal) || lower.Contains("pinhash", StringComparison.Ordinal) || lower.Contains("pinsalt", StringComparison.Ordinal)
            : lower.Contains(s, StringComparison.Ordinal));
    }

    internal static LogEventPropertyValue SanitizeValue(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string str } when !string.IsNullOrEmpty(str):
                var cleaned = SanitizeString(str);
                return cleaned == str ? value : new ScalarValue(cleaned);

            case StructureValue sv:
                var structChanged = false;
                var structProps = new List<LogEventProperty>(sv.Properties.Count);
                foreach (var prop in sv.Properties)
                {
                    if (IsSensitiveKey(prop.Name))
                    {
                        structProps.Add(new LogEventProperty(prop.Name, new ScalarValue("[REDACTED]")));
                        structChanged = true;
                    }
                    else
                    {
                        var child = SanitizeValue(prop.Value);
                        if (!ReferenceEquals(child, prop.Value)) structChanged = true;
                        structProps.Add(new LogEventProperty(prop.Name, child));
                    }
                }
                return structChanged ? new StructureValue(structProps, sv.TypeTag) : value;

            case DictionaryValue dv:
                var dictChanged = false;
                var newDict = new List<KeyValuePair<ScalarValue, LogEventPropertyValue>>(dv.Elements.Count);
                foreach (var kv in dv.Elements)
                {
                    var keyText = kv.Key.Value?.ToString();
                    if (IsSensitiveKey(keyText))
                    {
                        newDict.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(kv.Key, new ScalarValue("[REDACTED]")));
                        dictChanged = true;
                    }
                    else
                    {
                        var child = SanitizeValue(kv.Value);
                        if (!ReferenceEquals(child, kv.Value)) dictChanged = true;
                        newDict.Add(new KeyValuePair<ScalarValue, LogEventPropertyValue>(kv.Key, child));
                    }
                }
                return dictChanged ? new DictionaryValue(newDict) : value;

            case SequenceValue seq:
                var seqChanged = false;
                var items = new List<LogEventPropertyValue>(seq.Elements.Count);
                foreach (var el in seq.Elements)
                {
                    var child = SanitizeValue(el);
                    if (!ReferenceEquals(child, el)) seqChanged = true;
                    items.Add(child);
                }
                return seqChanged ? new SequenceValue(items) : value;

            default:
                return value;
        }
    }

    public static string SanitizeString(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var result = BearerRegex().Replace(input, "Bearer [REDACTED]");
        result = QueryTokenRegex().Replace(result, "$1[REDACTED]");
        result = KeyValueSecretRegex().Replace(result, "$1=[REDACTED]");
        result = JsonSecretRegex().Replace(result, "\"$1\":\"[REDACTED]\"");
        return result;
    }

    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-_\.=]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(@"([?&]access_token=)[^&\s""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QueryTokenRegex();

    [GeneratedRegex(@"\b(Password|Pwd|SigningPin|TemporarySigningPin|InitialPassword|TemporaryPassword|ApiKey|ClientSecret|SigningKey|MasterKey|QrHmacSecret|PrivateKey)\s*=\s*([^;\s&""']+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValueSecretRegex();

    [GeneratedRegex(@"""(password|initialPassword|temporaryPassword|signingPin|temporarySigningPin|currentPin|newPin|pinHash|pinSalt|encryptedPrivateKeyBlob|accessToken|refreshToken|clientSecret|apiKey|signingKey|masterKey|qrHmacSecret)""\s*:\s*""(?:\\.|[^""\\])*""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JsonSecretRegex();
}

/// <summary>
/// Wraps CompactJsonFormatter to guarantee final serialized logs (including exception messages and URLs)
/// never leak tokens, PINs, passwords, or connection-string credentials.
/// </summary>
public sealed class RedactingCompactJsonFormatter : ITextFormatter
{
    private readonly CompactJsonFormatter _inner = new();

    public void Format(LogEvent logEvent, TextWriter output)
    {
        using var sw = new StringWriter();
        _inner.Format(logEvent, sw);
        var sanitized = SensitiveDataRedactingEnricher.SanitizeString(sw.ToString());
        output.Write(sanitized);
    }
}

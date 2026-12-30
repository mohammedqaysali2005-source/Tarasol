using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using QRCoder;
using SkiaSharp;
using Tarasol.Application.Common.Interfaces;
using ZXing;
using ZXing.Common;
using ZXing.SkiaSharp;

namespace Tarasol.Infrastructure.Reporting;

public sealed class BarcodeGeneratorService : IBarcodeGenerator
{
    private readonly byte[] _hmacSecret;

    public BarcodeGeneratorService(
        IConfiguration configuration,
        Microsoft.Extensions.Hosting.IHostEnvironment environment)
    {
        var qrSecret = configuration["Security:QrHmacSecret"];
        if (!string.IsNullOrWhiteSpace(qrSecret))
        {
            _hmacSecret = SHA256.HashData(Encoding.UTF8.GetBytes(qrSecret));
            return;
        }

        if (Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsDevelopment(environment)
            || Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsEnvironment(environment, "IntegrationTesting"))
        {
            var devFallback = configuration["Jwt:SigningKey"] ?? "Tarasol_Default_QR_HMAC_Key_2026_DevOnly!";
            _hmacSecret = SHA256.HashData(Encoding.UTF8.GetBytes(devFallback));
            return;
        }

        throw new InvalidOperationException("Security:QrHmacSecret must be configured in non-development environments.");
    }

    public byte[] GenerateCode128Png(string value, int width = 320, int height = 90)
    {
        var writer = new BarcodeWriter
        {
            Format = BarcodeFormat.CODE_128,
            Options = new EncodingOptions
            {
                Width = width,
                Height = height,
                Margin = 4,
                PureBarcode = false
            }
        };

        using var bitmap = writer.Write(value);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public byte[] GenerateQrPng(string payload, int pixelsPerModule = 8)
    {
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(qrData);
        return pngQr.GetGraphic(pixelsPerModule);
    }

    public string GenerateSignedQrPayload(string registryNumber, short hijriYear, DateTimeOffset serverUtc)
    {
        var ts = serverUtc.ToUnixTimeSeconds();
        var canonical = $"{registryNumber.Trim().ToUpperInvariant()}|{hijriYear}|{ts}";
        var sig = ComputeHmacHex(canonical);

        return JsonSerializer.Serialize(new
        {
            v = 1,
            org = "TARASOL",
            reg = registryNumber.Trim().ToUpperInvariant(),
            yr = hijriYear,
            ts,
            sig
        });
    }

    public bool VerifySignedQrPayload(string payload, out string registryNumber, out short hijriYear)
    {
        registryNumber = string.Empty;
        hijriYear = 0;

        if (string.IsNullOrWhiteSpace(payload))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            if (!root.TryGetProperty("v", out var vProp) || vProp.GetInt32() != 1 ||
                !root.TryGetProperty("org", out var orgProp) || !string.Equals(orgProp.GetString(), "TARASOL", StringComparison.Ordinal) ||
                !root.TryGetProperty("reg", out var regProp) ||
                !root.TryGetProperty("yr", out var yrProp) ||
                !root.TryGetProperty("ts", out var tsProp) ||
                !root.TryGetProperty("sig", out var sigProp))
            {
                return false;
            }

            var reg = regProp.GetString() ?? string.Empty;
            var yr = yrProp.GetInt16();
            var ts = tsProp.GetInt64();
            var sig = sigProp.GetString() ?? string.Empty;

            var canonical = $"{reg.Trim().ToUpperInvariant()}|{yr}|{ts}";
            var expectedSig = ComputeHmacHex(canonical);

            var actualBytes = Encoding.ASCII.GetBytes(sig.ToUpperInvariant());
            var expectedBytes = Encoding.ASCII.GetBytes(expectedSig);

            if (actualBytes.Length != expectedBytes.Length ||
                !CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes))
            {
                return false;
            }

            registryNumber = reg;
            hijriYear = yr;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public string RenderZplLabel(ZplLabelRequest request)
    {
        var subjSafe = Truncate(SanitizeZpl(request.Subject), 48);
        var deptSafe = Truncate(SanitizeZpl(request.DepartmentName), 38);
        var regSafe = SanitizeZpl(request.RegistryNumber);
        var qrSafe = SanitizeZpl(request.SignedQrPayload);
        var shortSafe = Truncate(SanitizeZpl(string.IsNullOrWhiteSpace(request.AuthorityShortName) ? "تراسل" : request.AuthorityShortName), 36);

        if (!string.IsNullOrWhiteSpace(request.CustomZplTemplate))
        {
            return request.CustomZplTemplate
                .Replace("{{RegistryNumber}}", regSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{SubjectShort}}", subjSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{Subject}}", subjSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{DepartmentName}}", deptSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{Department}}", deptSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{HijriDate}}", SanitizeZpl(request.HijriDateText), StringComparison.OrdinalIgnoreCase)
                .Replace("{{GregorianDate}}", SanitizeZpl(request.GregorianDateText), StringComparison.OrdinalIgnoreCase)
                .Replace("{{QrPayload}}", qrSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{AuthorityShortName}}", shortSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{AuthorityShort}}", shortSafe, StringComparison.OrdinalIgnoreCase)
                .Replace("{{Secrecy}}", "نظام", StringComparison.OrdinalIgnoreCase);
        }

        var hijriSafe = SanitizeZpl(request.HijriDateText);
        var gregSafe = SanitizeZpl(request.GregorianDateText);

        if (string.Equals(request.SizeCode, "LBL-70X35", StringComparison.OrdinalIgnoreCase))
        {
            return $"""
                ^XA
                ^CI28
                ^PW560
                ^LL280
                ^FO24,18^A0N,26,26^FD{shortSafe} - {regSafe}^FS
                ^FO24,52^A0N,20,20^FD{subjSafe}^FS
                ^FO24,86^BY2,2,60^BCN,60,Y,N,N^FD{regSafe}^FS
                ^FO400,52^BQN,2,4^FDQA,{qrSafe}^FS
                ^FO24,175^A0N,18,18^FD{deptSafe} | {hijriSafe} ({gregSafe})^FS
                ^XZ
                """;
        }

        // Default: LBL-50X25 (50x25mm @ 203 DPI => ~400x200 dots)
        return $"""
            ^XA
            ^CI28
            ^PW400
            ^LL200
            ^FO18,14^A0N,22,22^FD{regSafe}^FS
            ^FO18,44^BY2,2,48^BCN,48,Y,N,N^FD{regSafe}^FS
            ^FO280,14^BQN,2,3^FDQA,{qrSafe}^FS
            ^FO18,132^A0N,18,18^FD{hijriSafe} | {deptSafe}^FS
            ^XZ
            """;
    }

    private string ComputeHmacHex(string canonical)
    {
        var bytes = HMACSHA256.HashData(_hmacSecret, Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes);
    }

    private static string SanitizeZpl(string input)
        => (input ?? string.Empty).Replace('^', ' ').Replace('~', ' ').Replace('\\', ' ').Replace('\r', ' ').Replace('\n', ' ');

    private static string Truncate(string input, int maxLen)
        => input.Length <= maxLen ? input : input[..maxLen] + "...";
}

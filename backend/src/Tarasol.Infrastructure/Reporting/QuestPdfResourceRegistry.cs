using System.Reflection;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace Tarasol.Infrastructure.Reporting;

public static class QuestPdfResourceRegistry
{
    private static int _initialized;
    private static readonly object InitLock = new();
    private static byte[] _emblemBytes = [];

    public static void EnsureInitialized()
    {
        if (_initialized == 1)
        {
            return;
        }

        lock (InitLock)
        {
            if (_initialized == 1)
            {
                return;
            }

            QuestPDF.Settings.License = LicenseType.Community;

            var asm = Assembly.GetExecutingAssembly();
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = asm.GetManifestResourceStream(name);
                    if (stream is not null)
                    {
                        FontManager.RegisterFont(stream);
                    }
                }
                else if (name.EndsWith("default-emblem.png", StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = asm.GetManifestResourceStream(name);
                    if (stream is not null)
                    {
                        using var ms = new MemoryStream();
                        stream.CopyTo(ms);
                        _emblemBytes = ms.ToArray();
                    }
                }
            }

            _initialized = 1;
        }
    }

    public static byte[] EmblemBytes
    {
        get
        {
            EnsureInitialized();
            return _emblemBytes;
        }
    }
}

using System.Printing;
using System.Runtime.InteropServices;
using System.Text;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Sends raw ZPL thermal label payloads directly to local/LAN Windows print queues.
/// </summary>
public static class RawPrinterHelper
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DOCINFO
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDocName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pOutputFile;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pDataType;
    }

    [DllImport("winspool.Drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, IntPtr pd);

    [DllImport("winspool.Drv", SetLastError = true)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.Drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool StartDocPrinter(IntPtr hPrinter, int level, [In] ref DOCINFO di);

    [DllImport("winspool.Drv", SetLastError = true)]
    private static extern bool EndDocPrinter(IntPtr hPrinter);

    [DllImport("winspool.Drv", SetLastError = true)]
    private static extern bool StartPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.Drv", SetLastError = true)]
    private static extern bool EndPagePrinter(IntPtr hPrinter);

    [DllImport("winspool.Drv", SetLastError = true)]
    private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

    public static IReadOnlyList<string> ListInstalledPrinters()
    {
        try
        {
            using var server = new LocalPrintServer();
            return server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .Select(q => q.FullName)
                .OrderBy(n => n)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public static bool SendRawZpl(string printerName, string zplContent)
    {
        if (string.IsNullOrWhiteSpace(printerName) || string.IsNullOrEmpty(zplContent))
        {
            return false;
        }

        var bytes = Encoding.UTF8.GetBytes(zplContent);
        var unmanagedPtr = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, unmanagedPtr, bytes.Length);

        var printerHandle = IntPtr.Zero;
        try
        {
            if (!OpenPrinter(printerName, out printerHandle, IntPtr.Zero))
            {
                return false;
            }

            var di = new DOCINFO
            {
                pDocName = "Tarasol Barcode Label ZPL",
                pOutputFile = null,
                pDataType = "RAW"
            };

            if (!StartDocPrinter(printerHandle, 1, ref di))
            {
                return false;
            }

            try
            {
                if (!StartPagePrinter(printerHandle))
                {
                    return false;
                }
                try
                {
                    return WritePrinter(printerHandle, unmanagedPtr, bytes.Length, out _);
                }
                finally
                {
                    EndPagePrinter(printerHandle);
                }
            }
            finally
            {
                EndDocPrinter(printerHandle);
            }
        }
        finally
        {
            if (printerHandle != IntPtr.Zero)
            {
                ClosePrinter(printerHandle);
            }
            Marshal.FreeCoTaskMem(unmanagedPtr);
        }
    }
}

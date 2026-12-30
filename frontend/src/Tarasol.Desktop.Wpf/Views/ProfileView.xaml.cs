using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tarasol.Desktop.Wpf.ViewModels;

namespace Tarasol.Desktop.Wpf.Views;

public partial class ProfileView : UserControl
{
    public ProfileView()
    {
        InitializeComponent();
    }

    private void ClearSignatureCanvas_Click(object sender, RoutedEventArgs e)
    {
        SignatureInkCanvas?.Strokes.Clear();
    }

    private async void SaveInkSignature_Click(object sender, RoutedEventArgs e)
    {
        if (SignatureInkCanvas is null || SignatureInkCanvas.Strokes.Count == 0)
        {
            if (DataContext is ProfileViewModel vmEmpty)
            {
                vmEmpty.ErrorMessage = "يرجى رسم التوقيع داخل اللوحة أولاً.";
            }
            return;
        }

        if (DataContext is not ProfileViewModel vm) return;

        var width = Math.Max(1, (int)Math.Ceiling(SignatureInkCanvas.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(SignatureInkCanvas.ActualHeight));
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            // Render pure strokes onto transparent background (no white fill box)
            SignatureInkCanvas.Strokes.Draw(dc);
        }

        var rtb = new RenderTargetBitmap(width, height, 96d, 96d, PixelFormats.Pbgra32);
        rtb.Render(dv);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        await using var ms = new MemoryStream();
        encoder.Save(ms);
        await vm.UploadVisualSignatureBytesAsync(ms.ToArray(), "drawn-signature.png");
    }
}

using System.Globalization;
using System.IO.Packaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FluentAssertions;
using LiveChartsCore.SkiaSharpView.WPF;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Converters;
using Tarasol.Desktop.Wpf.Views;
using Tarasol.Desktop.Wpf.Views.Controls;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class DesignSystemPhase7Tests
{
    private static void RunOnSta(Action action) => WpfTestHost.RunOnSta(action);

    [Fact]
    public void Application_Resources_Load_Official_Brand_Palette_Fonts_Icons_And_Controls()
    {
        RunOnSta(() =>
        {
            var res = Application.Current.Resources;

            ((Color)res["PrimaryForestColor"]).ToString().Should().Be("#FF114B43");
            ((Color)res["DeepForestColor"]).ToString().Should().Be("#FF0D3A34");
            ((Color)res["RoyalGoldColor"]).ToString().Should().Be("#FFB59454");
            ((Color)res["ParchmentBgColor"]).ToString().Should().Be("#FFFBF9F5");

            res["AlexandriaFont"].Should().BeOfType<FontFamily>();
            res["AmiriFont"].Should().BeOfType<FontFamily>();

            res["PrimaryButtonStyle"].Should().BeOfType<Style>();
            res["GoldButtonStyle"].Should().BeOfType<Style>();
            res["TarasolCardStyle"].Should().BeOfType<Style>();
            res["TarasolDataGridStyle"].Should().BeOfType<Style>();
            res["IconDashboard"].Should().NotBeNull();
            res["IconScanner"].Should().NotBeNull();
            res["IconArchive"].Should().NotBeNull();
            res["IconReport"].Should().NotBeNull();
        });
    }

    [Fact]
    public void Embedded_Default_Emblem_Logo_And_Font_Streams_Are_Resolvable()
    {
        RunOnSta(() =>
        {
            var emblemUri = new Uri("pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Images/default-emblem.png", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(emblemUri);
            streamInfo.Should().NotBeNull();
            streamInfo!.Stream.Length.Should().BeGreaterThan(1024);

            foreach (var fontName in new[] { "Alexandria-Regular.ttf", "Alexandria-Medium.ttf", "Alexandria-SemiBold.ttf", "Amiri-Regular.ttf" })
            {
                var fontUri = new Uri($"pack://application:,,,/Tarasol.Desktop.Wpf;component/Assets/Fonts/{fontName}", UriKind.Absolute);
                var fontStream = Application.GetResourceStream(fontUri);
                fontStream.Should().NotBeNull($"font {fontName} must be bundled cleanly");
            }
        });
    }

    [Fact]
    public void EmblemControl_MainWindow_And_SplashWindow_Instantiate_Rtl_Without_Errors()
    {
        RunOnSta(() =>
        {
            var emblem = new EmblemControl { ShowTitle = true, EmblemSize = 120 };
            emblem.FlowDirection.Should().Be(FlowDirection.RightToLeft);

            var mainWindow = new Tarasol.Desktop.Wpf.MainWindow();
            mainWindow.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            mainWindow.Close();

            var splash = new SplashWindow(TimeSpan.FromMilliseconds(200), _ => Task.FromResult(false));
            splash.FlowDirection.Should().Be(FlowDirection.RightToLeft);
            splash.Close();
        });
    }

    [Fact]
    public void CommonConverters_Format_Arabic_Status_Priority_And_Local_Time_Correctly()
    {
        var boolConv = new BoolToVisibilityConverter();
        boolConv.Convert(true, typeof(Visibility), null, CultureInfo.InvariantCulture).Should().Be(Visibility.Visible);
        boolConv.Convert(true, typeof(Visibility), "Invert", CultureInfo.InvariantCulture).Should().Be(Visibility.Collapsed);

        var statusConv = new CorrespondenceStatusToArabicConverter();
        statusConv.Convert("Settled", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("مسوّى ومنجز");
        statusConv.Convert("AwaitingReply", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("بانتظار الرد");

        var priorityConv = new PriorityToArabicConverter();
        priorityConv.Convert("VeryUrgent", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("فوري وعاجل جداً");

        var timeConv = new UtcToLocalDateTimeConverter();
        var utc = new DateTime(2026, 5, 10, 10, 15, 0, DateTimeKind.Utc);
        timeConv.Convert(utc, typeof(string), null, CultureInfo.InvariantCulture).Should().Be("2026/05/10 13:15");
    }

    [Fact]
    public void Arabic_Localization_Converters_Cover_Dropdown_Enums_And_Grid_Values()
    {
        var dir = new CorrespondenceDirectionToArabicConverter();
        foreach (CorrespondenceDirection v in Enum.GetValues<CorrespondenceDirection>())
            dir.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var sec = new SecrecyToArabicConverter();
        foreach (SecrecyLevel v in Enum.GetValues<SecrecyLevel>())
            sec.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var prio = new PriorityToArabicConverter();
        foreach (PriorityLevel v in Enum.GetValues<PriorityLevel>())
            prio.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var act = new RoutingActionTypeToArabicConverter();
        foreach (RoutingActionType v in Enum.GetValues<RoutingActionType>())
            act.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var rstat = new RoutingStatusToArabicConverter();
        foreach (RoutingStatus v in Enum.GetValues<RoutingStatus>())
            rstat.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var scan = new AttachmentScanModeToArabicConverter();
        foreach (AttachmentScanMode v in Enum.GetValues<AttachmentScanMode>())
            scan.Convert(v, typeof(string), null, CultureInfo.InvariantCulture)!.ToString().Should().NotBe(v.ToString());

        var color = new ColorModeToArabicConverter();
        color.Convert("Color", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("ألوان كاملة");
        color.Convert("Grayscale", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("تدرج رمادي");
        color.Convert("BlackAndWhite", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("أبيض وأسود");

        new LabelSizeToArabicConverter().Convert("LBL-50X25", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("50×25 مم (قياسي)");
        new NotificationCategoryToArabicConverter().Convert("Routing", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("إحالة");
        new LookupCategoryToArabicConverter().Convert("Governorate", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("المحافظة");
        new HistoryEventTypeToArabicConverter().Convert("Registered", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("قيد وإنشاء");
        new MimeTypeToArabicConverter().Convert("application/pdf", typeof(string), null, CultureInfo.InvariantCulture).Should().Be("مستند PDF");
    }

    [Fact]
    public void Views_Headers_Render_On_Physical_Right_And_Buttons_On_Physical_Left_In_Rtl()
    {
        RunOnSta(() =>
        {
            var pageTitleStyle = (Style)Application.Current.Resources["PageTitleStyle"];
            var dash = new DashboardView();
            var host = LayoutRtlInsideLtrOuter(dash, 1280, 740);

            var titleTb = FindVisual<TextBlock>(dash, tb => tb.Text.Contains("لوحة القيادة ومتابعة المراسلات"));
            titleTb.Should().NotBeNull();
            titleTb!.Style.Should().BeSameAs(pageTitleStyle);
            var titleRightX = titleTb.TranslatePoint(new Point(0, 0), host).X;
            titleRightX.Should().BeGreaterThan(host.ActualWidth * 0.65, "RTL Page title must start near the physical right edge");

            var refreshBtn = FindVisual<Button>(dash, b => Equals(b.Content, "تحديث المؤشرات"));
            refreshBtn.Should().NotBeNull();
            var btnRightX = refreshBtn!.TranslatePoint(new Point(0, 0), host).X;
            btnRightX.Should().BeLessThan(titleRightX - 200, "Action button in RTL header must sit to the physical left of the title");

            foreach (UserControl view in new UserControl[]
            {
                new CorrespondenceListView(),
                new CorrespondenceCardView(),
                new ReferralsInboxView(),
                new RoutingDispatchView(),
                new ArchiveBoxesView(),
                new DirectoryView(),
                new DocumentViewerView(),
                new BarcodeDeliveryView(),
                new ReportsHubView(),
                new NotificationsView(),
                new ExecutiveKpiView(),
                new LetterEditorView(),
                new ScannerStagingView(),
                new ProfileView()
            })
            {
                var vh = LayoutRtlInsideLtrOuter(view, 1200, 700);
                var hdr = FindVisual<TextBlock>(view, tb => ReferenceEquals(tb.Style, pageTitleStyle));
                hdr.Should().NotBeNull($"{view.GetType().Name} must have a PageTitleStyle heading");
                hdr!.TranslatePoint(new Point(0, 0), vh).X.Should().BeGreaterThan(vh.ActualWidth * 0.55,
                    $"{view.GetType().Name} header must align on the physical right side in RTL");
            }
        });
    }

    [Fact]
    public void CartesianCharts_And_Document_Images_Preserve_LeftToRight_To_Prevent_Mirroring()
    {
        RunOnSta(() =>
        {
            foreach (FrameworkElement chartHost in new FrameworkElement[] { new DashboardView(), new ExecutiveKpiView() })
            {
                LayoutRtlInsideLtrOuter(chartHost, 900, 600);
                var chart = FindVisual<CartesianChart>(chartHost);
                chart.Should().NotBeNull($"{chartHost.GetType().Name} must render a CartesianChart");
                chart!.FlowDirection.Should().Be(FlowDirection.LeftToRight);
            }

            var mainWindow = new Tarasol.Desktop.Wpf.MainWindow();
            var mainContent = (FrameworkElement)mainWindow.Content;
            mainWindow.Content = null;
            var mainOuter = LayoutRtlInsideLtrOuter(mainContent, 1280, 740);
            var emblemInSidebar = FindVisual<EmblemControl>(mainContent);
            var brandText = FindVisual<TextBlock>(mainContent, tb => tb.Visibility == Visibility.Visible && tb.ActualWidth > 0 && tb.Text.Contains("تـراسـل"));
            emblemInSidebar.Should().NotBeNull();
            brandText.Should().NotBeNull();
            var emblemCenter = emblemInSidebar!.TranslatePoint(new Point(emblemInSidebar.ActualWidth / 2, 0), mainOuter).X;
            var brandCenter = brandText!.TranslatePoint(new Point(brandText.ActualWidth / 2, 0), mainOuter).X;
            emblemCenter.Should().BeGreaterThan(
                brandCenter,
                "Emblem in RTL sidebar must sit to the physical right of the brand title");
            mainWindow.Close();

            foreach (FrameworkElement host in new FrameworkElement[]
            {
                new EmblemControl(),
                new DocumentViewerView(),
                new ReportsHubView(),
                new BarcodeDeliveryView(),
                new ScannerStagingView()
            })
            {
                LayoutRtlInsideLtrOuter(host, 900, 600);
                var images = FindAllVisuals<Image>(host);
                images.Should().NotBeEmpty($"{host.GetType().Name} should contain at least one Image element");
                foreach (var img in images)
                {
                    img.FlowDirection.Should().Be(FlowDirection.LeftToRight,
                        $"{host.GetType().Name} Image must set LeftToRight so barcodes, PDFs, and emblems are never mirrored");
                }
            }
        });
    }

    private static Grid LayoutRtlInsideLtrOuter(FrameworkElement child, double width, double height)
    {
        child.FlowDirection = FlowDirection.RightToLeft;
        var outer = new Grid
        {
            Width = width,
            Height = height,
            FlowDirection = FlowDirection.LeftToRight
        };
        outer.Children.Add(child);
        outer.Measure(new Size(width, height));
        outer.Arrange(new Rect(0, 0, width, height));
        outer.UpdateLayout();
        return outer;
    }

    private static T? FindVisual<T>(DependencyObject root, Func<T, bool>? predicate = null) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match && (predicate is null || predicate(match)))
            {
                return match;
            }
            var nested = FindVisual<T>(child, predicate);
            if (nested is not null)
            {
                return nested;
            }
        }
        return null;
    }

    private static List<T> FindAllVisuals<T>(DependencyObject root) where T : DependencyObject
    {
        var list = new List<T>();
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                list.Add(match);
            }
            list.AddRange(FindAllVisuals<T>(child));
        }
        return list;
    }
}

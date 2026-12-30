using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// SCR-17..19 Archive Boxes, Correspondence Assignment & SHA-256 Verified ZIP Bundle Export.
/// </summary>
public sealed partial class ArchiveBoxesViewModel : ViewModelBase
{
    private readonly ITarasolApiClient _api;
    private readonly ISessionContext _session;

    [ObservableProperty]
    private short? _filterHijriYear;

    [ObservableProperty]
    private ArchiveBoxDto? _selectedBox;

    [ObservableProperty]
    private CorrespondenceListItemDto? _selectedCorrespondenceToAssign;

    [ObservableProperty]
    private string _newBoxNumber = string.Empty;

    [ObservableProperty]
    private string _newBoxTitle = string.Empty;

    [ObservableProperty]
    private short _newBoxHijriYear = 1448;

    [ObservableProperty]
    private Guid? _newBoxDepartmentId;

    [ObservableProperty]
    private string _newBoxShelfLocation = "رف A-1";

    [ObservableProperty]
    private int _newBoxCapacity = 50;

    [ObservableProperty]
    private int _newBoxRetentionYears = 10;

    [ObservableProperty]
    private string _assignFileCode = string.Empty;

    [ObservableProperty]
    private ArchiveFolderDto? _selectedFolder;

    [ObservableProperty]
    private string _newFolderCode = string.Empty;

    [ObservableProperty]
    private string _newFolderNameAr = string.Empty;

    [ObservableProperty]
    private bool _showFoldersTab;

    public ObservableCollection<ArchiveBoxDto> Boxes { get; } = [];
    public ObservableCollection<ArchiveFolderDto> Folders { get; } = [];
    public ObservableCollection<DepartmentDto> Departments { get; } = [];
    public ObservableCollection<CorrespondenceListItemDto> Correspondences { get; } = [];

    public ArchiveBoxesViewModel(ITarasolApiClient api, ISessionContext session)
    {
        _api = api;
        _session = session;
        _newBoxHijriYear = session.ActiveHijriYear;
    }

    public bool CanManageArchive => _session.HasPermission("Archive.Create") || _session.HasPermission("Archive.Edit");
    public bool CanExportArchive => _session.HasPermission("Archive.Export") || _session.HasPermission("Reports.Export");

    public event EventHandler<Guid>? OpenDocumentViewerForCorrespondenceRequested;

    [RelayCommand]
    public async Task LoadAsync()
    {
        await RunSafeAsync(async () =>
        {
            var boxTask = _api.GetArchiveBoxesAsync(FilterHijriYear);
            var folderTask = _api.GetArchiveFoldersAsync();
            var depTask = _api.GetDepartmentsAsync();
            var corrTask = _api.GetCorrespondencesAsync(new CorrespondenceQueryFilter { Page = 1, PageSize = 100 });
            await Task.WhenAll(boxTask, folderTask, depTask, corrTask);

            Boxes.Clear();
            foreach (var b in boxTask.Result) Boxes.Add(b);
            SelectedBox ??= Boxes.FirstOrDefault();

            Folders.Clear();
            foreach (var f in folderTask.Result) Folders.Add(f);
            // M4-B08: leave SelectedFolder empty by default so user chooses intentionally

            Departments.Clear();
            foreach (var d in depTask.Result) Departments.Add(d);

            Correspondences.Clear();
            foreach (var c in corrTask.Result.Items) Correspondences.Add(c);
            SelectedCorrespondenceToAssign ??= Correspondences.FirstOrDefault();
        });
    }

    [RelayCommand]
    private void ClearSelectedFolder() => SelectedFolder = null;

    [RelayCommand]
    private async Task CreateBoxAsync()
    {
        if (string.IsNullOrWhiteSpace(NewBoxNumber) || string.IsNullOrWhiteSpace(NewBoxTitle))
        {
            ErrorMessage = "يرجى إدخال رقم الصندوق وعنوانه.";
            return;
        }
        if (NewBoxCapacity <= 0 || NewBoxRetentionYears < 0)
        {
            ErrorMessage = "سعة الصندوق يجب أن تكون أكبر من صفر ومدة الحفظ صفر أو أكثر.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.CreateArchiveBoxAsync(new CreateBoxRequestDto(
                NewBoxNumber.Trim(), NewBoxTitle.Trim(), NewBoxHijriYear, NewBoxDepartmentId,
                NewBoxShelfLocation.Trim(), null, null, NewBoxCapacity, NewBoxRetentionYears));
            NewBoxNumber = string.Empty;
            NewBoxTitle = string.Empty;
            await LoadAsync();
        }, "تم إنشاء الصندوق الأرشيفي بنجاح.");
    }

    [RelayCommand]
    private async Task AssignCorrespondenceAsync()
    {
        if (SelectedBox is null || SelectedCorrespondenceToAssign is null)
        {
            ErrorMessage = "اختر الصندوق والمعاملة لتسكينها في الأرشيف.";
            return;
        }
        if (string.IsNullOrWhiteSpace(AssignFileCode))
        {
            ErrorMessage = "أدخل رمز الملف الأرشيفي قبل التسكين.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.AssignArchiveAsync(new AssignArchiveRequestDto(
                SelectedCorrespondenceToAssign.Id, SelectedBox.Id, AssignFileCode.Trim(), "تسكين أرشيفي من النظام", SelectedFolder?.Id));
            AssignFileCode = string.Empty;
            await LoadAsync();
        }, "تم إيداع المعاملة وتسكينها في الصندوق الأرشيفي.");
    }

    [RelayCommand]
    private void SwitchArchiveMode(string mode) => ShowFoldersTab = mode == "folders";

    [RelayCommand]
    private async Task CreateFolderAsync()
    {
        if (string.IsNullOrWhiteSpace(NewFolderCode) || string.IsNullOrWhiteSpace(NewFolderNameAr))
        {
            ErrorMessage = "يرجى إدخال رمز المجلد الموضوعي واسمه.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            await _api.CreateArchiveFolderAsync(new CreateArchiveFolderRequestDto(
                null, NewFolderCode.Trim(), NewFolderNameAr.Trim(), NewBoxDepartmentId, NewBoxRetentionYears));
            NewFolderCode = string.Empty;
            NewFolderNameAr = string.Empty;
            await LoadAsync();
        }, "تم إنشاء المجلد الموضوعي للأرشيف بنجاح.");
    }

    [RelayCommand]
    private async Task PrintBoxIndexAsync()
    {
        if (SelectedBox is null) return;
        await RunSafeAsync(async () =>
        {
            var report = await _api.GenerateReportAsync("RPT-05", ReportOutputFormat.Pdf, new ReportFilterRequestDto { BoxId = SelectedBox.Id });
            var dlg = new SaveFileDialog { FileName = report.FileName, Filter = "PDF Document (*.pdf)|*.pdf" };
            if (dlg.ShowDialog() == true)
            {
                await File.WriteAllBytesAsync(dlg.FileName, report.Content);
                SuccessMessage = $"تم حفظ فهرس الصندوق الأرشيفي: {dlg.FileName}";
            }
        });
    }

    [RelayCommand]
    private async Task ExportVerifiedZipAsync()
    {
        if (SelectedBox is null || !CanExportArchive)
        {
            ErrorMessage = "يرجى اختيار صندوق والتحقق من صلاحية التصدير.";
            return;
        }

        await RunSafeAsync(async () =>
        {
            var boxItems = await _api.GetBoxCorrespondencesAsync(SelectedBox.Id);

            var payloads = new List<ZipArchiveEntryPayload>();
            foreach (var item in boxItems.Where(i => i.AttachmentCount > 0))
            {
                var detail = await _api.GetCorrespondenceDetailAsync(item.CorrespondenceId);
                foreach (var att in detail.Attachments)
                {
                    var dl = await _api.DownloadStampedAttachmentAsync(att.Id, "ExportZip");
                    var expectedDelivered = !string.IsNullOrWhiteSpace(dl.DeliveredSha256) ? dl.DeliveredSha256 : att.Sha256Hash;
                    payloads.Add(new ZipArchiveEntryPayload(
                        $"{item.RegistryNumber.Replace('/', '-')}_{dl.FileName}",
                        dl.Bytes,
                        expectedDelivered,
                        dl.OriginalSha256 ?? att.Sha256Hash,
                        dl.DeliveredSha256,
                        dl.TraceEventCode));
                }
            }

            if (payloads.Count == 0)
            {
                ErrorMessage = "لا توجد مرفقات متاحة للتصدير في معاملات هذا الصندوق.";
                return;
            }

            var dlg = new SaveFileDialog
            {
                FileName = $"Tarasol-Archive-{SelectedBox.BoxNumber}.zip",
                Filter = "ZIP Archive (*.zip)|*.zip"
            };
            if (dlg.ShowDialog() == true)
            {
                // M4-P02: stream verified ZIP directly to disk instead of duplicating bytes in MemoryStream
                using (var fs = File.Create(dlg.FileName))
                {
                    DocumentRenderHelper.WriteVerifiedZipArchive(
                        fs,
                        SelectedBox.BoxNumber,
                        payloads,
                        _session.CurrentUser?.Username ?? "system",
                        _session.CurrentUser?.ForensicTraceCode);
                }
                SuccessMessage = $"تم تصدير حزمة ZIP آمنة تضم {payloads.Count} ملف + manifest.json موثّق ببصمة SHA-256.";
            }
        });
    }

    [RelayCommand]
    private void OpenViewerForSelected()
    {
        if (SelectedCorrespondenceToAssign is not null)
        {
            OpenDocumentViewerForCorrespondenceRequested?.Invoke(this, SelectedCorrespondenceToAssign.Id);
        }
    }
}

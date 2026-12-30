using CommunityToolkit.Mvvm.ComponentModel;
using Tarasol.Desktop.Wpf.Services;

namespace Tarasol.Desktop.Wpf.ViewModels;

/// <summary>
/// Shared MVVM ViewModel base providing unified async busy state, RFC 7807 error display, and status feedback.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string? _successMessage;

    protected void ClearMessages()
    {
        ErrorMessage = null;
        SuccessMessage = null;
    }

    protected async Task<bool> RunSafeAsync(Func<Task> action, string? successBanner = null)
    {
        if (IsBusy)
        {
            return false;
        }

        ClearMessages();
        IsBusy = true;
        try
        {
            await action();
            if (string.IsNullOrWhiteSpace(ErrorMessage) && !string.IsNullOrWhiteSpace(successBanner))
            {
                SuccessMessage = successBanner;
            }
            return string.IsNullOrWhiteSpace(ErrorMessage);
        }
        catch (TarasolApiException apiEx)
        {
            ErrorMessage = apiEx.RetryAfterSeconds.HasValue
                ? $"{apiEx.Message} (متاح بعد {apiEx.RetryAfterSeconds.Value} ثانية)"
                : apiEx.Message;
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            ErrorMessage = $"حدث خطأ غير متوقع: {ex.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

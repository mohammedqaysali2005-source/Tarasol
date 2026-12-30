using System.Net;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Represents an API HTTP failure translated from RFC 7807 ProblemDetails.
/// </summary>
public sealed class TarasolApiException : Exception
{
    public TarasolApiException(
        HttpStatusCode statusCode,
        string messageAr,
        string? errorCode = null,
        int? retryAfterSeconds = null)
        : base(messageAr)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        RetryAfterSeconds = retryAfterSeconds;
    }

    public HttpStatusCode StatusCode { get; }
    public string? ErrorCode { get; }
    public int? RetryAfterSeconds { get; }
}

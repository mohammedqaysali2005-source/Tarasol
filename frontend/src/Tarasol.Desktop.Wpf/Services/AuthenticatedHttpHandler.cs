using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Tarasol.Desktop.Wpf.Api;

namespace Tarasol.Desktop.Wpf.Services;

/// <summary>
/// Attaches Bearer tokens, synchronizes server clock from response headers, and serializes JWT refresh on 401.
/// </summary>
public sealed class AuthenticatedHttpHandler : DelegatingHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ISessionContext _session;
    private readonly AppConfiguration _config;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    public AuthenticatedHttpHandler(ISessionContext session, AppConfiguration config)
    {
        _session = session;
        _config = config;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        var isAuthAnonymous = path.EndsWith("/api/auth/login", StringComparison.OrdinalIgnoreCase)
                              || path.EndsWith("/api/auth/refresh", StringComparison.OrdinalIgnoreCase);

        if (!isAuthAnonymous && !string.IsNullOrWhiteSpace(_session.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _session.AccessToken);
        }

        var response = await base.SendAsync(request, cancellationToken);
        SyncClockFromHeader(response);

        if (response.StatusCode == HttpStatusCode.Unauthorized && !isAuthAnonymous)
        {
            var previousToken = _session.AccessToken;
            if (await TryRefreshTokenAsync(previousToken, cancellationToken))
            {
                using var retryRequest = await CloneHttpRequestMessageAsync(request, cancellationToken);
                retryRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _session.AccessToken);
                response.Dispose();
                response = await base.SendAsync(retryRequest, cancellationToken);
                SyncClockFromHeader(response);
            }
            else
            {
                _session.TerminateSession("انتهت صلاحية جلسة العمل. يرجى تسجيل الدخول مجدداً.");
            }
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && !isAuthAnonymous)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (body.Contains("BR-MUST-CHANGE-PASSWORD", StringComparison.OrdinalIgnoreCase))
            {
                _session.NotifyMustChangePassword();
            }
            response.Content = new StringContent(body, System.Text.Encoding.UTF8, response.Content.Headers.ContentType?.MediaType ?? "application/problem+json");
        }

        return response;
    }

    private void SyncClockFromHeader(HttpResponseMessage response)
    {
        if (response.Headers.Date.HasValue)
        {
            _session.SyncServerClock(response.Headers.Date.Value);
        }
    }

    private async Task<bool> TryRefreshTokenAsync(string? failedToken, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.Equals(_session.AccessToken, failedToken, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(_session.AccessToken))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(_session.RefreshToken))
            {
                return false;
            }

            using var rawClient = new HttpClient { BaseAddress = new Uri(_config.ApiBaseUrl) };
            using var refreshResp = await rawClient.PostAsJsonAsync(
                "/api/auth/refresh",
                new AuthRefreshRequest(_session.RefreshToken),
                JsonOptions,
                cancellationToken);

            if (!refreshResp.IsSuccessStatusCode)
            {
                return false;
            }

            var auth = await refreshResp.Content.ReadFromJsonAsync<AuthLoginResponse>(JsonOptions, cancellationToken);
            if (auth is null || string.IsNullOrWhiteSpace(auth.AccessToken))
            {
                return false;
            }

            _session.UpdateTokens(auth);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static async Task<HttpRequestMessage> CloneHttpRequestMessageAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri)
        {
            Version = request.Version
        };

        if (request.Content is not null)
        {
            var bytes = await request.Content.ReadAsByteArrayAsync(ct);
            clone.Content = new ByteArrayContent(bytes);
            foreach (var header in request.Content.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        foreach (var header in request.Headers)
        {
            if (!string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
            {
                clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return clone;
    }
}

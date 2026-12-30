using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Tarasol.Desktop.Wpf.Services;
using Xunit;

namespace Tarasol.Desktop.Tests;

public sealed class Phase10CompletionWpfTests
{
    [Fact]
    public void CorrespondenceCardView_RegistrationDate_Is_OneWay_And_ReadOnly()
    {
        var xamlPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "src", "Tarasol.Desktop.Wpf", "Views", "CorrespondenceCardView.xaml"));
        var xaml = File.ReadAllText(xamlPath);
        xaml.Should().Contain("ServerDateDisplay, Mode=OneWay");
        xaml.Should().Contain("IsReadOnly=\"True\"");
    }

    [Fact]
    public async Task TarasolApiClient_Login_Sends_DesktopWpf_And_Logout_Sends_Empty_Body_M1_B11()
    {
        string? loginBody = null;
        string? logoutBody = null;

        var handler = new CaptureHandler(async req =>
        {
            if (req.RequestUri!.AbsolutePath == "/api/auth/login")
            {
                loginBody = await req.Content!.ReadAsStringAsync();
                var json = JsonSerializer.Serialize(new
                {
                    accessToken = "tok",
                    refreshToken = "rt",
                    accessTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(1),
                    refreshTokenExpiresAtUtc = DateTimeOffset.UtcNow.AddHours(8),
                    user = new
                    {
                        id = Guid.NewGuid(),
                        employeeId = Guid.NewGuid(),
                        username = "u1",
                        fullNameAr = "موظف",
                        jobTitleAr = "موظف",
                        departmentId = Guid.NewGuid(),
                        departmentNameAr = "إدارة",
                        roleCode = "RegistryClerk",
                        roleNameAr = "موظف قيد",
                        isAdminApp = false,
                        rlsScopeLevel = 2,
                        clearanceLevel = 1,
                        mustChangePassword = false,
                        allowedHijriYears = new short[] { 1448 },
                        permissions = Array.Empty<string>(),
                        serverUtcNow = DateTimeOffset.UtcNow,
                        todayHijriDate = "1448-07-10",
                        forensicTraceCode = "TR-1234-5"
                    }
                });
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (req.RequestUri!.AbsolutePath == "/api/auth/logout")
            {
                logoutBody = req.Content is null ? null : await req.Content.ReadAsStringAsync();
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5000") };
        var session = new SessionContext();
        var client = new TarasolApiClient(http, session);

        await client.LoginAsync("u1", "pw");
        loginBody.Should().Contain("\"clientApp\":\"DesktopWpf\"");

        await client.LogoutAsync();
        logoutBody.Should().BeNullOrEmpty();
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _fn;
        public CaptureHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => _fn(request);
    }
}

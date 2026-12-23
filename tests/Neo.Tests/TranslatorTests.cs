using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Neo.Web.Services;

namespace Neo.Tests;

public class TranslatorTests : IDisposable
{
    private class Soniox : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status = HttpStatusCode.Created;
        public HttpRequestMessage? Last;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent("""{"api_key":"temp-1","expires_at":"2026-12-23T10:00:00Z"}""", null, "application/json") });
        }
    }

    private class Env(string root) : IWebHostEnvironment
    {
        public string ContentRootPath { get; set; } = root;
        public string WebRootPath { get; set; } = root;
        public string ApplicationName { get; set; } = "Neo";
        public string EnvironmentName { get; set; } = "Test";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }

    private readonly string _root = Directory.CreateTempSubdirectory("neo-tr").FullName;
    private readonly Soniox _soniox = new();
    private readonly TranslatorService _service;

    public TranslatorTests() => _service = new TranslatorService(_soniox, new EphemeralDataProtectionProvider(),
        new ConfigurationBuilder().Build(), new Env(_root), NullLogger<TranslatorService>.Instance);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Key_is_stored_encrypted_and_only_a_temporary_key_goes_out()
    {
        await _service.SaveKeyAsync("  chiave-segreta ", eu: true);

        Assert.True(_service.IsConfigured);
        Assert.DoesNotContain("chiave-segreta", File.ReadAllText(Path.Combine(_root, "App_Data", "traduttore.json")));
        var session = await _service.CreateSessionAsync();
        Assert.Equal("temp-1", session.Key);
        Assert.Equal("wss://stt-rt.eu.soniox.com/transcribe-websocket", session.Url);
        Assert.Equal("https://api.eu.soniox.com/v1/auth/temporary-api-key", _soniox.Last!.RequestUri!.ToString());
        Assert.Equal("chiave-segreta", _soniox.Last.Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task Rejected_key_is_not_saved()
    {
        _soniox.Status = HttpStatusCode.Unauthorized;
        await Assert.ThrowsAsync<TranslatorException>(() => _service.SaveKeyAsync("sbagliata", eu: false));
        Assert.False(_service.IsConfigured);
    }

    [Fact]
    public async Task Session_without_key_explains_what_to_do()
    {
        var e = await Assert.ThrowsAsync<TranslatorException>(() => _service.CreateSessionAsync());
        Assert.Contains("chiave", e.Message);
    }
}

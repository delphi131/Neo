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
    private class Azure : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status = HttpStatusCode.OK;
        public HttpRequestMessage? Last;
        public string Body = "temp-1";
        public string? Sent;
        public HttpClient CreateClient(string name) => new(this, false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            Sent = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Status) { Content = new StringContent(Body) };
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
    private readonly Azure _azure = new();
    private readonly TranslatorService _service;

    public TranslatorTests() => _service = new TranslatorService(_azure, new EphemeralDataProtectionProvider(),
        new ConfigurationBuilder().Build(), new Env(_root), NullLogger<TranslatorService>.Instance);

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Key_is_stored_encrypted_and_only_a_temporary_key_goes_out()
    {
        await _service.SaveKeyAsync("azure", "  chiaveSegreta1 ", "West Europe");

        Assert.True(_service.IsConfigured("azure"));
        Assert.DoesNotContain("chiaveSegreta1", File.ReadAllText(Path.Combine(_root, "App_Data", "traduttore.json")));
        var session = await _service.CreateSessionAsync("azure");
        Assert.Equal("temp-1", session.Token);
        Assert.Equal("westeurope", session.Target);
        Assert.Equal("https://westeurope.api.cognitive.microsoft.com/sts/v1.0/issueToken", _azure.Last!.RequestUri!.ToString());
        Assert.Equal("chiaveSegreta1", _azure.Last.Headers.GetValues("Ocp-Apim-Subscription-Key").Single());
    }

    [Fact]
    public async Task Rejected_key_is_not_saved()
    {
        _azure.Status = HttpStatusCode.Unauthorized;
        await Assert.ThrowsAsync<TranslatorException>(() => _service.SaveKeyAsync("azure", "sbagliata", "westeurope"));
        Assert.False(_service.IsConfigured("azure"));
    }

    [Theory]
    [InlineData("evil.com/")]
    [InlineData("a.b")]
    [InlineData("")]
    public async Task Region_cannot_change_the_called_host(string region)
    {
        await Assert.ThrowsAsync<TranslatorException>(() => _service.SaveKeyAsync("azure", "chiave1", region));
        Assert.Null(_azure.Last);
    }

    [Fact]
    public async Task Session_without_key_explains_what_to_do()
    {
        var e = await Assert.ThrowsAsync<TranslatorException>(() => _service.CreateSessionAsync("azure"));
        Assert.Contains("chiave", e.Message);
    }

    [Fact]
    public async Task Soniox_key_lives_next_to_the_azure_one_and_can_be_removed()
    {
        await _service.SaveKeyAsync("azure", "chiave1", "westeurope");
        _azure.Body = """{"api_key":"temp-2"}""";
        await _service.SaveKeyAsync("soniox", "chiave2", "eu");

        var session = await _service.CreateSessionAsync("soniox");
        Assert.Equal(new TranslatorSession("temp-2", "wss://stt-rt.eu.soniox.com/transcribe-websocket"), session);
        Assert.Equal("https://api.eu.soniox.com/v1/auth/temporary-api-key", _azure.Last!.RequestUri!.ToString());
        Assert.Equal("chiave2", _azure.Last.Headers.Authorization!.Parameter);

        await _service.RemoveKeyAsync("soniox");
        Assert.False(_service.IsConfigured("soniox"));
        Assert.True(_service.IsConfigured("azure"));
    }

    [Fact]
    public async Task Written_text_is_translated_row_by_row()
    {
        _azure.Body = """[{"translations":[{"text":"Hello","to":"en"}]},{"translations":[{"text":"See you tomorrow","to":"en"}]}]""";
        await _service.SaveKeyAsync("testo", "chiave3", "westeurope");

        Assert.Equal(["Hello", "See you tomorrow"], await _service.TranslateAsync("it", ["Ciao", "A domani"]));
        Assert.EndsWith("/translate?api-version=3.0&from=it&to=en", _azure.Last!.RequestUri!.ToString());
        Assert.Equal("westeurope", _azure.Last.Headers.GetValues("Ocp-Apim-Subscription-Region").Single());
        Assert.Contains("\"Text\":\"Ciao\"", _azure.Sent, StringComparison.OrdinalIgnoreCase);
        await Assert.ThrowsAsync<TranslatorException>(() => _service.TranslateAsync("it", [new string('a', 5001)]));
        await Assert.ThrowsAsync<TranslatorException>(() => _service.TranslateAsync("fr", ["a"]));
    }
}

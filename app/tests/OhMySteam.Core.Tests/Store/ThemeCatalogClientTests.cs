using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using OhMySteam.Core.Store;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Tests.Store;

public sealed class ThemeCatalogClientTests : IDisposable
{
    private const string IndexUrl = "https://raw.githubusercontent.com/Neotoxic-off/oh-my-steam/master/store/index.json";
    private const string SignatureUrl = "https://raw.githubusercontent.com/Neotoxic-off/oh-my-steam/master/store/index.json.sig";
    private const string Commit = "7ee71886395d02414837970245bffccfa7a4e431";
    private const string ThemeUrl = "https://raw.githubusercontent.com/Neotoxic-off/oh-my-steam/" + Commit + "/themes/nord/theme.css";
    private const string Overlay = ":root { --adw-window-bg: #2e3440 !important; }";

    private static readonly byte[] IndexBytes = Encoding.UTF8.GetBytes("""
        { "schemaVersion": 1, "themes": [
          { "id": "nord", "name": "Nord", "version": "0.1.0", "author": "oh-my-steam",
            "description": "Arctic blues.", "commit": "7ee71886395d02414837970245bffccfa7a4e431", "sha256": "00" } ] }
        """);

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly FakeHttpHandler _handler = new();
    private readonly HttpClient _http;
    private readonly ThemeCatalogClient _client;

    public ThemeCatalogClientTests()
    {
        _http = new HttpClient(_handler);
        _client = new ThemeCatalogClient(_http, _key);
    }

    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
        _key.Dispose();
    }

    [Fact]
    public async Task FetchIndexAsync_WithValidSignature_ReturnsThemes()
    {
        ServeSignedIndex(_key.SignData(IndexBytes, HashAlgorithmName.SHA256));

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().BeNull();
        StoreEntry entry = result.Value.Should().BeOfType<StoreIndex>().Which.Themes.Should().ContainSingle().Subject;
        entry.Id.Should().Be("nord");
        entry.Description.Should().Be("Arctic blues.");
    }

    [Fact]
    public async Task FetchIndexAsync_WithBadSignature_Fails()
    {
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        ServeSignedIndex(other.SignData(IndexBytes, HashAlgorithmName.SHA256));

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Value.Should().BeNull();
        result.Error.Should().Be("Store index signature did not verify.");
    }

    [Fact]
    public async Task FetchIndexAsync_WithSignatureNotBase64_Fails()
    {
        _handler.Serve(IndexUrl, IndexBytes).Serve(SignatureUrl, Encoding.ASCII.GetBytes("not base64!"));

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be("Store index signature is not valid base64.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenIndexMissing_FailsWithHttpStatus()
    {
        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Value.Should().BeNull();
        result.Error.Should().Be($"Download of {IndexUrl} failed: HTTP 404.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenNetworkFails_ReturnsError()
    {
        _handler.Fail(IndexUrl, new HttpRequestException("No such host."));

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be($"Download of {IndexUrl} failed: No such host.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenSignatureMissing_FailsWithHttpStatus()
    {
        _handler.Serve(IndexUrl, IndexBytes);

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be($"Download of {SignatureUrl} failed: HTTP 404.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenSignatureOversize_Fails()
    {
        _handler.Serve(IndexUrl, IndexBytes).Serve(SignatureUrl, new byte[1025]);

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be($"Download of {SignatureUrl} exceeds 1024 bytes.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenReadFails_ReturnsError()
    {
        _handler.Fail(IndexUrl, new IOException("Connection reset."));

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be($"Download of {IndexUrl} failed: Connection reset.");
    }

    [Fact]
    public async Task FetchIndexAsync_WhenRequestTimesOut_ReturnsTimeout()
    {
        _handler.Fail(IndexUrl, new TaskCanceledException());

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().Be($"Download of {IndexUrl} timed out.");
    }

    [Fact]
    public async Task FetchIndexAsync_WithByteOrderMarks_ParsesThemes()
    {
        byte[] index = [.. Encoding.UTF8.Preamble, .. IndexBytes];
        string signature = Convert.ToBase64String(_key.SignData(index, HashAlgorithmName.SHA256));
        _handler.Serve(IndexUrl, index).Serve(SignatureUrl, [.. Encoding.UTF8.Preamble, .. Encoding.ASCII.GetBytes(signature)]);

        StoreResult<StoreIndex> result = await _client.FetchIndexAsync(CancellationToken.None);

        result.Error.Should().BeNull();
        result.Value.Should().BeOfType<StoreIndex>().Which.Themes.Should().ContainSingle();
    }

    [Fact]
    public async Task DownloadThemeAsync_WithByteOrderMark_StripsIt()
    {
        byte[] css = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(Overlay)];
        _handler.Serve(ThemeUrl, css);

        StoreResult<string> result = await _client.DownloadThemeAsync(Entry(StoreSignature.Sha256Hex(css)), CancellationToken.None);

        result.Value.Should().Be(Overlay);
    }

    [Fact]
    public async Task DownloadThemeAsync_WithPinnedHash_ReturnsCssFromPinnedCommit()
    {
        byte[] css = Encoding.UTF8.GetBytes(Overlay);
        _handler.Serve(ThemeUrl, css);

        StoreResult<string> result = await _client.DownloadThemeAsync(Entry(StoreSignature.Sha256Hex(css)), CancellationToken.None);

        result.Error.Should().BeNull();
        result.Value.Should().Be(Overlay);
        _handler.Requests.Should().Equal(ThemeUrl);
    }

    [Theory]
    [InlineData("../store")]
    [InlineData("Nord")]
    [InlineData("nord/x")]
    [InlineData("nord\n")]
    [InlineData("")]
    public async Task DownloadThemeAsync_WithInvalidId_FailsWithoutRequest(string id)
    {
        StoreEntry entry = new() { Id = id, Commit = Commit, Sha256 = "00" };

        StoreResult<string> result = await _client.DownloadThemeAsync(entry, CancellationToken.None);

        result.Error.Should().Be("Store entry has an invalid theme id.");
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("master")]
    [InlineData("7ee71886")]
    [InlineData("7EE71886395D02414837970245BFFCCFA7A4E431")]
    [InlineData("7ee71886395d02414837970245bffccfa7a4e4311")]
    [InlineData("../../evil/7ee71886395d02414837970245bffcc")]
    [InlineData(Commit + "\n")]
    public async Task DownloadThemeAsync_WithInvalidCommit_FailsWithoutRequest(string commit)
    {
        StoreEntry entry = new() { Id = "nord", Commit = commit, Sha256 = "00" };

        StoreResult<string> result = await _client.DownloadThemeAsync(entry, CancellationToken.None);

        result.Error.Should().Be("Theme 'nord' has an invalid commit.");
        _handler.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DownloadThemeAsync_WhenOversize_Fails(bool declareLength)
    {
        byte[] css = new byte[CssSanitizer.MaxBytes + 1];
        _handler.Serve(ThemeUrl, css, declareLength);

        StoreResult<string> result = await _client.DownloadThemeAsync(Entry(StoreSignature.Sha256Hex(css)), CancellationToken.None);

        result.Error.Should().Be($"Download of {ThemeUrl} exceeds {CssSanitizer.MaxBytes} bytes.");
    }

    [Fact]
    public async Task DownloadThemeAsync_WithHashMismatch_Fails()
    {
        _handler.Serve(ThemeUrl, Encoding.UTF8.GetBytes(Overlay));

        StoreResult<string> result = await _client.DownloadThemeAsync(Entry(new string('0', 64)), CancellationToken.None);

        result.Value.Should().BeNull();
        result.Error.Should().Be("Theme 'nord' does not match its pinned hash.");
    }

    [Fact]
    public async Task DownloadThemeAsync_WhenSanitizerRejects_Fails()
    {
        byte[] css = Encoding.UTF8.GetBytes("@import url(https://evil.example/x.css);");
        _handler.Serve(ThemeUrl, css);

        StoreResult<string> result = await _client.DownloadThemeAsync(Entry(StoreSignature.Sha256Hex(css)), CancellationToken.None);

        result.Value.Should().BeNull();
        result.Error.Should().StartWith("Theme 'nord' was rejected by the CSS filter: ");
    }

    private static StoreEntry Entry(string sha256) => new() { Id = "nord", Commit = Commit, Sha256 = sha256 };

    private void ServeSignedIndex(byte[] signature) =>
        _handler.Serve(IndexUrl, IndexBytes).Serve(SignatureUrl, Encoding.ASCII.GetBytes(Convert.ToBase64String(signature) + "\n"));
}

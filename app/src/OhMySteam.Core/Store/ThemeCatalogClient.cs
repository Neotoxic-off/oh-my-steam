using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OhMySteam.Core.Theming;

namespace OhMySteam.Core.Store;

/// <summary>Fetches the signed theme catalogue and pinned theme overlays from the GitHub repository.
/// Every index field is untrusted until checked: ids and commits are validated before they reach a URL,
/// and downloaded CSS must match its pinned hash and pass the CSS filter.</summary>
public sealed partial class ThemeCatalogClient
{
    private const string RawRoot = "https://raw.githubusercontent.com/Neotoxic-off/oh-my-steam/";
    private const int MaxIndexBytes = 1024 * 1024;
    private const int MaxSignatureBytes = 1024;
    private const char ByteOrderMark = '\uFEFF';

    private static readonly Uri IndexUri = new(RawRoot + "master/store/index.json");
    private static readonly Uri SignatureUri = new(RawRoot + "master/store/index.json.sig");

    private readonly HttpClient _http;
    private readonly ECDsa _publicKey;

    public ThemeCatalogClient(HttpClient http, ECDsa publicKey)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(publicKey);
        _http = http;
        _publicKey = publicKey;
    }

    /// <summary>A git commit id: exactly 40 lowercase hex characters.</summary>
    [GeneratedRegex(@"^[0-9a-f]{40}\z")]
    private static partial Regex CommitPattern();

    /// <summary>Downloads the index and its detached signature, and parses the index only if it verifies.</summary>
    public async Task<StoreResult<StoreIndex>> FetchIndexAsync(CancellationToken cancellationToken)
    {
        StoreResult<byte[]> index = await DownloadAsync(IndexUri, MaxIndexBytes, cancellationToken).ConfigureAwait(false);
        if (index.Value is null)
        {
            return new StoreResult<StoreIndex>(null, index.Error);
        }

        StoreResult<byte[]> signature = await DownloadAsync(SignatureUri, MaxSignatureBytes, cancellationToken).ConfigureAwait(false);
        if (signature.Value is null)
        {
            return new StoreResult<StoreIndex>(null, signature.Error);
        }

        byte[] decoded = new byte[MaxSignatureBytes];
        string signatureText = Encoding.UTF8.GetString(signature.Value).TrimStart(ByteOrderMark).Trim();
        if (!Convert.TryFromBase64String(signatureText, decoded, out int length))
        {
            return new StoreResult<StoreIndex>(null, "Store index signature is not valid base64.");
        }

        bool loaded = StoreIndexLoader.TryLoad(index.Value, decoded.AsSpan(0, length), _publicKey, out StoreIndex? parsed, out string? error);
        return loaded ? new StoreResult<StoreIndex>(parsed, null) : new StoreResult<StoreIndex>(null, error);
    }

    /// <summary>Downloads a theme's overlay CSS at its pinned commit, then checks its hash and the CSS filter.</summary>
    public async Task<StoreResult<string>> DownloadThemeAsync(StoreEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!ThemeManifest.IdPattern().IsMatch(entry.Id))
        {
            return new StoreResult<string>(null, "Store entry has an invalid theme id.");
        }

        if (!CommitPattern().IsMatch(entry.Commit))
        {
            return new StoreResult<string>(null, $"Theme '{entry.Id}' has an invalid commit.");
        }

        Uri uri = new($"{RawRoot}{entry.Commit}/themes/{entry.Id}/theme.css");
        StoreResult<byte[]> download = await DownloadAsync(uri, CssSanitizer.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (download.Value is null)
        {
            return new StoreResult<string>(null, download.Error);
        }

        return CheckOverlay(entry, download.Value);
    }

    private static StoreResult<string> CheckOverlay(StoreEntry entry, byte[] content)
    {
        if (!StoreSignature.MatchesHash(content, entry.Sha256))
        {
            return new StoreResult<string>(null, $"Theme '{entry.Id}' does not match its pinned hash.");
        }

        string css = Encoding.UTF8.GetString(content).TrimStart(ByteOrderMark);
        CssSanitizeResult check = CssSanitizer.Inspect(css);
        if (!check.IsSafe)
        {
            string rules = string.Join(", ", check.Violations.Select(violation => violation.Rule).Distinct());
            return new StoreResult<string>(null, $"Theme '{entry.Id}' was rejected by the CSS filter: {rules}.");
        }

        return new StoreResult<string>(css, null);
    }

    private async Task<StoreResult<byte[]>> DownloadAsync(Uri uri, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using HttpResponseMessage response = await _http
                .GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new StoreResult<byte[]>(null, $"Download of {uri} failed: HTTP {(int)response.StatusCode}.");
            }

            if (response.Content.Headers.ContentLength > maxBytes)
            {
                return TooLarge(uri, maxBytes);
            }

            using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            return await ReadBoundedAsync(stream, uri, maxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            return new StoreResult<byte[]>(null, $"Download of {uri} failed: {exception.Message}");
        }
        catch (IOException exception)
        {
            return new StoreResult<byte[]>(null, $"Download of {uri} failed: {exception.Message}");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new StoreResult<byte[]>(null, $"Download of {uri} timed out.");
        }
    }

    /// <summary>Reads at most <paramref name="maxBytes"/>, so a server that omits or lies about its
    /// length cannot make us buffer an unbounded body.</summary>
    private static async Task<StoreResult<byte[]>> ReadBoundedAsync(
        Stream stream, Uri uri, int maxBytes, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[maxBytes + 1];
        int total = 0;
        int read;
        while (total < buffer.Length
            && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken).ConfigureAwait(false)) > 0)
        {
            total += read;
        }

        return total > maxBytes ? TooLarge(uri, maxBytes) : new StoreResult<byte[]>(buffer[..total], null);
    }

    private static StoreResult<byte[]> TooLarge(Uri uri, int maxBytes) =>
        new(null, $"Download of {uri} exceeds {maxBytes} bytes.");
}

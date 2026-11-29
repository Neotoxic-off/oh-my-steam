using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OhMySteam.Core.Store;

/// <summary>Loads the store index only after its signature verifies, so unsigned or tampered
/// catalogues are never parsed into themes the user can install.</summary>
public static class StoreIndexLoader
{
    /// <summary>Verifies the detached signature, then parses the index.</summary>
    /// <param name="indexBytes">Raw bytes of the index JSON, exactly as signed.</param>
    /// <param name="signature">Detached ECDSA P-256 / SHA-256 signature (IEEE P1363).</param>
    /// <param name="publicKey">The pinned store public key.</param>
    public static bool TryLoad(
        ReadOnlySpan<byte> indexBytes,
        ReadOnlySpan<byte> signature,
        ECDsa publicKey,
        out StoreIndex? index,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        index = null;

        if (!StoreSignature.Verify(indexBytes, signature, publicKey))
        {
            error = "Store index signature did not verify.";
            return false;
        }

        try
        {
            index = JsonSerializer.Deserialize(WithoutByteOrderMark(indexBytes), CoreJsonContext.Default.StoreIndex);
        }
        catch (JsonException exception)
        {
            error = $"Store index is not valid JSON: {exception.Message}";
            return false;
        }

        if (index is null)
        {
            error = "Store index is empty.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>The signature covers the raw bytes, but the JSON reader rejects a leading UTF-8 BOM.</summary>
    private static ReadOnlySpan<byte> WithoutByteOrderMark(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes;
}

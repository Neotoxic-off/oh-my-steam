using System;
using System.Security.Cryptography;

namespace OhMySteam.Core.Store;

/// <summary>Verifies the store index signature and checks downloaded theme content against its pinned hash.</summary>
public static class StoreSignature
{
    /// <summary>True when <paramref name="signature"/> is a valid ECDSA P-256 / SHA-256 signature of
    /// <paramref name="indexBytes"/> under <paramref name="publicKey"/> (IEEE P1363 format).</summary>
    public static bool Verify(ReadOnlySpan<byte> indexBytes, ReadOnlySpan<byte> signature, ECDsa publicKey)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        return publicKey.VerifyData(indexBytes, signature, HashAlgorithmName.SHA256);
    }

    /// <summary>Lowercase hex SHA-256 of <paramref name="content"/>, as stored in a <see cref="StoreEntry"/>.</summary>
    public static string Sha256Hex(ReadOnlySpan<byte> content) =>
        Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>True when <paramref name="content"/> hashes to <paramref name="expectedHex"/>.</summary>
    public static bool MatchesHash(ReadOnlySpan<byte> content, string expectedHex)
    {
        ArgumentNullException.ThrowIfNull(expectedHex);
        return Sha256Hex(content).Equals(expectedHex, StringComparison.OrdinalIgnoreCase);
    }
}

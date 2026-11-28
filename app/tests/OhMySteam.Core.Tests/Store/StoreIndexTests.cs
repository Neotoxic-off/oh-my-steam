using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using OhMySteam.Core.Store;

namespace OhMySteam.Core.Tests.Store;

public sealed class StoreIndexTests
{
    private static readonly byte[] IndexBytes = Encoding.UTF8.GetBytes("""
        { "schemaVersion": 1, "themes": [
          { "id": "dracula", "name": "Dracula", "version": "1.0.0", "author": "zeno",
            "commit": "abc123", "sha256": "00ff" } ] }
        """);

    [Fact]
    public void TryLoad_WithValidSignature_ParsesThemes()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] signature = key.SignData(IndexBytes, HashAlgorithmName.SHA256);

        bool ok = StoreIndexLoader.TryLoad(IndexBytes, signature, key, out StoreIndex? index, out string? error);

        ok.Should().BeTrue();
        error.Should().BeNull();
        index!.Themes.Should().ContainSingle().Which.Id.Should().Be("dracula");
    }

    [Fact]
    public void TryLoad_WithTamperedIndex_Fails()
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] signature = key.SignData(IndexBytes, HashAlgorithmName.SHA256);
        byte[] tampered = (byte[])IndexBytes.Clone();
        tampered[20] ^= 0xFF;

        bool ok = StoreIndexLoader.TryLoad(tampered, signature, key, out StoreIndex? index, out string? error);

        ok.Should().BeFalse();
        index.Should().BeNull();
        error.Should().Contain("signature");
    }

    [Fact]
    public void TryLoad_WithWrongKey_Fails()
    {
        using ECDsa signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        byte[] signature = signer.SignData(IndexBytes, HashAlgorithmName.SHA256);

        StoreIndexLoader.TryLoad(IndexBytes, signature, other, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void MatchesHash_IsCaseInsensitiveHex()
    {
        byte[] css = Encoding.UTF8.GetBytes("body{}");
        string hex = StoreSignature.Sha256Hex(css);

        StoreSignature.MatchesHash(css, hex.ToUpperInvariant()).Should().BeTrue();
        StoreSignature.MatchesHash(css, "deadbeef").Should().BeFalse();
    }
}

using System;
using System.IO;
using System.Security.Cryptography;

// Signs the store index with ECDSA P-256 / SHA-256, and generates the keypair.
// The private key stays a CI secret; the public key is pinned in the app.
//
//   store-sign keygen <private.pem> <public.b64>
//   store-sign sign   <index.json> <private.pem> <index.json.sig>
//   store-sign verify <index.json> <index.json.sig> <public.b64>

return args switch
{
    ["keygen", string privatePath, string publicPath] => KeyGen(privatePath, publicPath),
    ["sign", string indexPath, string privatePath, string sigPath] => Sign(indexPath, privatePath, sigPath),
    ["verify", string indexPath, string sigPath, string publicPath] => Verify(indexPath, sigPath, publicPath),
    _ => Usage(),
};

static int KeyGen(string privatePath, string publicPath)
{
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    File.WriteAllText(privatePath, key.ExportPkcs8PrivateKeyPem());
    File.WriteAllText(publicPath, Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
    Console.WriteLine($"Wrote private key to {privatePath} and public key to {publicPath}.");
    return 0;
}

static int Sign(string indexPath, string privatePath, string sigPath)
{
    byte[] index = File.ReadAllBytes(indexPath);
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    key.ImportFromPem(File.ReadAllText(privatePath));
    byte[] signature = key.SignData(index, HashAlgorithmName.SHA256);
    File.WriteAllText(sigPath, Convert.ToBase64String(signature));
    Console.WriteLine($"Signed {indexPath} -> {sigPath}.");
    return 0;
}

static int Verify(string indexPath, string sigPath, string publicPath)
{
    byte[] index = File.ReadAllBytes(indexPath);
    byte[] signature = Convert.FromBase64String(File.ReadAllText(sigPath).Trim());
    using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(File.ReadAllText(publicPath).Trim()), out _);
    bool ok = key.VerifyData(index, signature, HashAlgorithmName.SHA256);
    Console.WriteLine(ok ? "Signature OK." : "Signature INVALID.");
    return ok ? 0 : 1;
}

static int Usage()
{
    Console.Error.WriteLine("""
        usage:
          store-sign keygen <private.pem> <public.b64>
          store-sign sign   <index.json> <private.pem> <index.json.sig>
          store-sign verify <index.json> <index.json.sig> <public.b64>
        """);
    return 2;
}

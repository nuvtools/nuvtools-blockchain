using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NuvTools.Blockchain.Azure.Test;

/// <summary>
/// A key pair with its certificate, standing in for a ledger service identity or a ledger node.
/// </summary>
internal sealed class TestLedgerIdentity : IDisposable
{
    public required ECDsa Key { get; init; }
    public required X509Certificate2 Certificate { get; init; }

    public string CertificatePem => Certificate.ExportCertificatePem();

    /// <summary>A self-signed identity, like a ledger service certificate.</summary>
    public static TestLedgerIdentity SelfSigned(string name)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        return new TestLedgerIdentity { Key = key, Certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(90)) };
    }

    /// <summary>An identity whose certificate is signed by <paramref name="issuer"/>, like a node endorsed by the service.</summary>
    public static TestLedgerIdentity IssuedBy(string name, TestLedgerIdentity issuer)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        var certificate = request.Create(
            issuer.Certificate.SubjectName,
            X509SignatureGenerator.CreateForECDsa(issuer.Key),
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddDays(90),
            RandomNumberGenerator.GetBytes(16));

        return new TestLedgerIdentity { Key = key, Certificate = certificate };
    }

    public void Dispose()
    {
        Certificate.Dispose();
        Key.Dispose();
    }
}

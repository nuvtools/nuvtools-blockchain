using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace NuvTools.Blockchain.Azure;

/// <summary>
/// Verifies Azure Confidential Ledger write receipts, following the procedure Azure documents for them
/// (https://learn.microsoft.com/azure/confidential-ledger/verify-write-transaction-receipts):
/// <list type="number">
/// <item>compute the leaf (the transaction hash) from the receipt's leaf components;</item>
/// <item>walk the Merkle proof from the leaf up to the root;</item>
/// <item>check the signing node's signature over that root;</item>
/// <item>check that the node's certificate was endorsed by the ledger service identity, directly or through the
/// receipt's service endorsements (earlier service identities, after a ledger recovery).</item>
/// </list>
/// The verification needs nothing but the receipt and the service certificate, so a receipt kept today can be checked
/// again later, offline.
/// </summary>
public static class ConfidentialLedgerReceiptVerifier
{
    /// <summary>
    /// Verifies a receipt.
    /// </summary>
    /// <param name="receipt">The <c>receipt</c> object of the ledger's receipt response.</param>
    /// <param name="transactionId">The transaction the receipt was requested for (<c>view.seqno</c>).</param>
    /// <param name="serviceCertificate">The ledger service identity certificate, from the identity service.</param>
    /// <returns>The receipt data and the verification outcome.</returns>
    /// <exception cref="FormatException">The transaction ID or the receipt is malformed.</exception>
    public static LedgerReceipt Verify(JsonElement receipt, string transactionId, X509Certificate2 serviceCertificate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);
        ArgumentNullException.ThrowIfNull(serviceCertificate);

        var sequenceNumber = ParseSequenceNumber(transactionId);
        var (leaf, belongsToTransaction) = ComputeLeaf(receipt, transactionId);
        var root = ComputeRoot(leaf, receipt);

        using var nodeCertificate = X509Certificate2.CreateFromPem(GetString(receipt, "cert"));
        var endorsements = receipt.TryGetProperty("serviceEndorsements", out var e) && e.ValueKind == JsonValueKind.Array
            ? e.EnumerateArray().Select(c => X509Certificate2.CreateFromPem(c.GetString()!)).ToList()
            : [];

        try
        {
            var verification = !belongsToTransaction
                ? LedgerReceiptVerification.TransactionMismatch
                : !IsValidSignature(nodeCertificate, root, Convert.FromBase64String(GetString(receipt, "signature")))
                    ? LedgerReceiptVerification.InvalidSignature
                    : !IsEndorsedByService(nodeCertificate, endorsements, serviceCertificate)
                        ? LedgerReceiptVerification.UntrustedNode
                        : LedgerReceiptVerification.Verified;

            return new LedgerReceipt
            {
                TransactionId = transactionId,
                SequenceNumber = sequenceNumber,
                TransactionHash = ToHex(leaf),
                RootHash = ToHex(root),
                NodeId = GetString(receipt, "nodeId"),
                Verification = verification
            };
        }
        finally
        {
            foreach (var endorsement in endorsements)
                endorsement.Dispose();
        }
    }

    /// <summary>
    /// The sequence number of a transaction ID in the <c>view.seqno</c> form (e.g. <c>15.6977</c> → 6977).
    /// </summary>
    /// <exception cref="FormatException">The transaction ID is not in the <c>view.seqno</c> form.</exception>
    public static long ParseSequenceNumber(string transactionId)
    {
        var parts = transactionId.Split('.');
        if (parts.Length != 2
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var sequenceNumber))
            throw new FormatException($"Transaction ID '{transactionId}' is not in the 'view.seqno' form.");

        return sequenceNumber;
    }

    /// <summary>
    /// The leaf is SHA-256(writeSetDigest ‖ SHA-256(commitEvidence) ‖ claimsDigest). The commit evidence
    /// (<c>ce:view.seqno:…</c>) names the transaction, which ties the receipt to the one requested. Receipts in the
    /// older format carry the leaf itself, without the components.
    /// </summary>
    private static (byte[] Leaf, bool BelongsToTransaction) ComputeLeaf(JsonElement receipt, string transactionId)
    {
        if (!receipt.TryGetProperty("leafComponents", out var components))
            return (Convert.FromHexString(GetString(receipt, "leaf")), true);

        var commitEvidence = GetString(components, "commitEvidence");
        var leaf = SHA256.HashData([
            .. Convert.FromHexString(GetString(components, "writeSetDigest")),
            .. SHA256.HashData(Encoding.UTF8.GetBytes(commitEvidence)),
            .. Convert.FromHexString(GetString(components, "claimsDigest"))]);

        return (leaf, commitEvidence.StartsWith($"ce:{transactionId}:", StringComparison.Ordinal));
    }

    /// <summary>
    /// Each proof step hashes the current value with a sibling: <c>left</c> goes before it, <c>right</c> after it.
    /// </summary>
    private static byte[] ComputeRoot(byte[] leaf, JsonElement receipt)
    {
        var current = leaf;

        if (!receipt.TryGetProperty("proof", out var proof) || proof.ValueKind != JsonValueKind.Array)
            return current;

        foreach (var step in proof.EnumerateArray())
        {
            if (step.TryGetProperty("left", out var left))
                current = SHA256.HashData([.. Convert.FromHexString(left.GetString()!), .. current]);
            else if (step.TryGetProperty("right", out var right))
                current = SHA256.HashData([.. current, .. Convert.FromHexString(right.GetString()!)]);
            else
                throw new FormatException("Receipt proof step has neither 'left' nor 'right'.");
        }

        return current;
    }

    /// <summary>The node signs the root itself (as a pre-computed SHA-256 digest), with ECDSA.</summary>
    private static bool IsValidSignature(X509Certificate2 nodeCertificate, byte[] root, byte[] signature)
    {
        using var key = nodeCertificate.GetECDsaPublicKey();
        return key is not null && key.VerifyHash(root, signature, DSASignatureFormat.Rfc3279DerSequence);
    }

    /// <summary>
    /// node → each service endorsement in order → service: every certificate must be signed by the next one's key.
    /// Only the signatures are checked, not the validity dates: a receipt stays valid after the node certificate that
    /// signed it expires.
    /// </summary>
    private static bool IsEndorsedByService(X509Certificate2 nodeCertificate, List<X509Certificate2> endorsements, X509Certificate2 serviceCertificate)
    {
        var current = nodeCertificate;
        foreach (var endorsement in endorsements)
        {
            if (!IsSignedBy(current, endorsement))
                return false;
            current = endorsement;
        }

        return IsSignedBy(current, serviceCertificate);
    }

    private static bool IsSignedBy(X509Certificate2 certificate, X509Certificate2 issuer)
    {
        using var issuerKey = issuer.GetECDsaPublicKey();
        if (issuerKey is null)
            return false;

        // Certificate ::= SEQUENCE { tbsCertificate, signatureAlgorithm AlgorithmIdentifier, signatureValue BIT STRING }
        var reader = new AsnReader(certificate.RawData, AsnEncodingRules.DER).ReadSequence();
        var toBeSigned = reader.ReadEncodedValue();
        var algorithm = reader.ReadSequence().ReadObjectIdentifier();
        var signature = reader.ReadBitString(out _);

        HashAlgorithmName? hash = algorithm switch
        {
            "1.2.840.10045.4.3.2" => HashAlgorithmName.SHA256,
            "1.2.840.10045.4.3.3" => HashAlgorithmName.SHA384,
            "1.2.840.10045.4.3.4" => HashAlgorithmName.SHA512,
            _ => null
        };

        return hash is { } name && issuerKey.VerifyData(toBeSigned.Span, signature, name, DSASignatureFormat.Rfc3279DerSequence);
    }

    private static string GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new FormatException($"Receipt is missing '{name}'.");

    private static string ToHex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}

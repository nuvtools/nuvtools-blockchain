using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NuvTools.Blockchain.Azure.Test;

/// <summary>
/// Builds a receipt the way Azure Confidential Ledger does: leaf from its components, a two-step Merkle proof, and the
/// signing node's ECDSA signature over the resulting root.
/// </summary>
internal static class TestReceipt
{
    public static readonly string WriteSetDigest = Hex(SHA256.HashData("write set"u8));
    public static readonly string ClaimsDigest = new('0', 64);
    public static readonly string LeftSibling = Hex(SHA256.HashData("left"u8));
    public static readonly string RightSibling = Hex(SHA256.HashData("right"u8));

    public static string CommitEvidence(string transactionId) => $"ce:{transactionId}:{new string('a', 64)}";

    public static byte[] Leaf(string transactionId) => SHA256.HashData([
        .. Convert.FromHexString(WriteSetDigest),
        .. SHA256.HashData(Encoding.UTF8.GetBytes(CommitEvidence(transactionId))),
        .. Convert.FromHexString(ClaimsDigest)]);

    public static byte[] Root(byte[] leaf)
    {
        var afterLeft = SHA256.HashData([.. Convert.FromHexString(LeftSibling), .. leaf]);
        return SHA256.HashData([.. afterLeft, .. Convert.FromHexString(RightSibling)]);
    }

    /// <summary>A receipt for <paramref name="transactionId"/>, signed by <paramref name="node"/>.</summary>
    public static JsonObject Create(string transactionId, TestLedgerIdentity node, params TestLedgerIdentity[] serviceEndorsements)
    {
        var root = Root(Leaf(transactionId));

        var receipt = new JsonObject
        {
            ["cert"] = node.CertificatePem,
            ["leafComponents"] = new JsonObject
            {
                ["claimsDigest"] = ClaimsDigest,
                ["commitEvidence"] = CommitEvidence(transactionId),
                ["writeSetDigest"] = WriteSetDigest
            },
            ["nodeId"] = "node-1",
            ["proof"] = new JsonArray(new JsonObject { ["left"] = LeftSibling }, new JsonObject { ["right"] = RightSibling }),
            ["signature"] = Convert.ToBase64String(node.Key.SignHash(root, DSASignatureFormat.Rfc3279DerSequence))
        };

        if (serviceEndorsements.Length > 0)
            receipt["serviceEndorsements"] = new JsonArray([.. serviceEndorsements.Select(e => (JsonNode)e.CertificatePem)]);

        return receipt;
    }

    public static JsonElement ToElement(JsonObject receipt) => JsonDocument.Parse(receipt.ToJsonString()).RootElement;

    public static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
}

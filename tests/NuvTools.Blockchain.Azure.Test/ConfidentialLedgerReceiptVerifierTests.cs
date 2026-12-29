using System.Text.Json.Nodes;

namespace NuvTools.Blockchain.Azure.Test;

[TestFixture]
public class ConfidentialLedgerReceiptVerifierTests
{
    private const string TransactionId = "15.6977";

    [Test]
    public void Verify_ReceiptSignedByANodeOfTheService_IsVerified()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(
            TestReceipt.ToElement(TestReceipt.Create(TransactionId, node)), TransactionId, service.Certificate);

        var leaf = TestReceipt.Leaf(TransactionId);
        Assert.Multiple(() =>
        {
            Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.Verified));
            Assert.That(receipt.IsVerified, Is.True);
            Assert.That(receipt.TransactionId, Is.EqualTo(TransactionId));
            Assert.That(receipt.SequenceNumber, Is.EqualTo(6977));
            Assert.That(receipt.TransactionHash, Is.EqualTo(TestReceipt.Hex(leaf)));
            Assert.That(receipt.RootHash, Is.EqualTo(TestReceipt.Hex(TestReceipt.Root(leaf))));
            Assert.That(receipt.NodeId, Is.EqualTo("node-1"));
        });
    }

    [Test]
    public void Verify_ChangedWriteSet_IsAnInvalidSignature()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var json = TestReceipt.Create(TransactionId, node);
        json["leafComponents"]!["writeSetDigest"] = new string('b', 64);

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(TestReceipt.ToElement(json), TransactionId, service.Certificate);

        Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.InvalidSignature));
    }

    [Test]
    public void Verify_ChangedProof_IsAnInvalidSignature()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var json = TestReceipt.Create(TransactionId, node);
        json["proof"] = new JsonArray(new JsonObject { ["right"] = TestReceipt.LeftSibling }, new JsonObject { ["left"] = TestReceipt.RightSibling });

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(TestReceipt.ToElement(json), TransactionId, service.Certificate);

        Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.InvalidSignature));
    }

    [Test]
    public void Verify_ReceiptOfAnotherTransaction_IsATransactionMismatch()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(
            TestReceipt.ToElement(TestReceipt.Create("15.6978", node)), TransactionId, service.Certificate);

        Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.TransactionMismatch));
    }

    [Test]
    public void Verify_NodeOfAnotherService_IsUntrusted()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var otherService = TestLedgerIdentity.SelfSigned("Other Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", otherService);

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(
            TestReceipt.ToElement(TestReceipt.Create(TransactionId, node)), TransactionId, service.Certificate);

        Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.UntrustedNode));
    }

    [Test]
    public void Verify_NodeOfAPreviousServiceIdentity_IsVerifiedThroughTheEndorsements()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var previousService = TestLedgerIdentity.IssuedBy("CCF Service previous", service);
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", previousService);

        var withEndorsements = ConfidentialLedgerReceiptVerifier.Verify(
            TestReceipt.ToElement(TestReceipt.Create(TransactionId, node, previousService)), TransactionId, service.Certificate);
        var withoutEndorsements = ConfidentialLedgerReceiptVerifier.Verify(
            TestReceipt.ToElement(TestReceipt.Create(TransactionId, node)), TransactionId, service.Certificate);

        Assert.Multiple(() =>
        {
            Assert.That(withEndorsements.Verification, Is.EqualTo(LedgerReceiptVerification.Verified));
            Assert.That(withoutEndorsements.Verification, Is.EqualTo(LedgerReceiptVerification.UntrustedNode));
        });
    }

    [Test]
    public void Verify_OlderFormatWithTheLeafItself_IsVerified()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var json = TestReceipt.Create(TransactionId, node);
        json.Remove("leafComponents");
        json["leaf"] = TestReceipt.Hex(TestReceipt.Leaf(TransactionId));

        var receipt = ConfidentialLedgerReceiptVerifier.Verify(TestReceipt.ToElement(json), TransactionId, service.Certificate);

        Assert.That(receipt.Verification, Is.EqualTo(LedgerReceiptVerification.Verified));
    }

    [Test]
    public void Verify_ReceiptWithoutSignature_IsMalformed()
    {
        using var service = TestLedgerIdentity.SelfSigned("CCF Service");
        using var node = TestLedgerIdentity.IssuedBy("CCF Node", service);

        var json = TestReceipt.Create(TransactionId, node);
        json.Remove("signature");

        Assert.Throws<FormatException>(() =>
            ConfidentialLedgerReceiptVerifier.Verify(TestReceipt.ToElement(json), TransactionId, service.Certificate));
    }

    [TestCase("15.6977", 6977)]
    [TestCase("2.40", 40)]
    public void ParseSequenceNumber_ViewDotSeqno_IsTheSeqno(string transactionId, long expected)
        => Assert.That(ConfidentialLedgerReceiptVerifier.ParseSequenceNumber(transactionId), Is.EqualTo(expected));

    [TestCase("abc")]
    [TestCase("15")]
    [TestCase("15.")]
    [TestCase("1.2.3")]
    [TestCase("-1.2")]
    public void ParseSequenceNumber_OtherForms_AreRejected(string transactionId)
        => Assert.Throws<FormatException>(() => ConfidentialLedgerReceiptVerifier.ParseSequenceNumber(transactionId));
}

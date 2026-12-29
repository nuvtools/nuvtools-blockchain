namespace NuvTools.Blockchain.Azure.Test;

[TestFixture]
public class ConfidentialLedgerResponsesTests
{
    [TestCase("""{"state":"Committed","transactionId":"15.6977"}""", LedgerTransactionState.Committed)]
    [TestCase("""{"state":"Pending","transactionId":"15.6977"}""", LedgerTransactionState.Pending)]
    [TestCase("""{"state":"Unknown","transactionId":"15.6977"}""", LedgerTransactionState.NotFound)]
    [TestCase("""{"state":"Invalid","transactionId":"15.6977"}""", LedgerTransactionState.NotFound)]
    [TestCase("""{"transactionId":"15.6977"}""", LedgerTransactionState.NotFound)]
    public void ParseTransactionState_MapsTheLedgerState(string content, LedgerTransactionState expected)
        => Assert.That(ConfidentialLedgerResponses.ParseTransactionState(BinaryData.FromString(content)), Is.EqualTo(expected));

    [TestCase(404, true)]
    [TestCase(400, true)]
    [TestCase(200, false)]
    [TestCase(401, false)]
    [TestCase(403, false)]
    [TestCase(500, false)]
    [TestCase(503, false)]
    public void IsUnknownTransaction_OnlyNotFoundAndBadRequest(int status, bool expected)
        => Assert.That(ConfidentialLedgerResponses.IsUnknownTransaction(status), Is.EqualTo(expected));

    [Test]
    public void LedgerIdFrom_IsTheFirstLabelOfTheHost()
        => Assert.That(ConfidentialLedgerResponses.LedgerIdFrom("https://hd-contrato-acl-uat.confidential-ledger.azure.com"), Is.EqualTo("hd-contrato-acl-uat"));
}

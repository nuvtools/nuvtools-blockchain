using System.Text.Json;

namespace NuvTools.Blockchain.Azure;

/// <summary>
/// Reads the Azure Confidential Ledger answers that the service maps to its own results.
/// </summary>
internal static class ConfidentialLedgerResponses
{
    /// <summary>
    /// The ledger answers 404 for a transaction it never had and 400 for an ID it cannot parse; both mean the ledger does
    /// not know the transaction.
    /// </summary>
    public static bool IsUnknownTransaction(int status) => status is 400 or 404;

    /// <summary>
    /// Maps the <c>state</c> of a transaction status answer. Anything other than Committed or Pending (CCF also reports
    /// Unknown and Invalid, the latter for a transaction that was rolled back) means it is not in the ledger.
    /// </summary>
    public static LedgerTransactionState ParseTransactionState(BinaryData content)
    {
        using var json = JsonDocument.Parse(content);

        var state = json.RootElement.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String
            ? s.GetString()
            : null;

        return state switch
        {
            "Committed" => LedgerTransactionState.Committed,
            "Pending" => LedgerTransactionState.Pending,
            _ => LedgerTransactionState.NotFound
        };
    }

    /// <summary>The ledger id is the first label of the ledger endpoint host (<c>https://{ledgerId}.confidential-ledger.azure.com</c>).</summary>
    public static string LedgerIdFrom(string ledgerEndpoint) => new Uri(ledgerEndpoint).Host.Split('.')[0];
}

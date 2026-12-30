namespace NuvTools.Blockchain;

/// <summary>
/// The state of a transaction in the ledger.
/// </summary>
public enum LedgerTransactionState
{
    /// <summary>
    /// The ledger does not know the transaction: it was never written, the id is malformed, or it was rolled back.
    /// </summary>
    NotFound,

    /// <summary>
    /// The ledger received the transaction but has not committed it yet.
    /// </summary>
    Pending,

    /// <summary>
    /// The transaction is committed: it is part of the ledger and can no longer be changed or removed.
    /// </summary>
    Committed
}

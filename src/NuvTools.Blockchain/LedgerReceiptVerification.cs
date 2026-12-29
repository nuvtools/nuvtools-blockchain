namespace NuvTools.Blockchain;

/// <summary>
/// The outcome of verifying a ledger receipt.
/// </summary>
public enum LedgerReceiptVerification
{
    /// <summary>
    /// The receipt proves the transaction: the proof leads to a root signed by a node that the ledger service endorsed.
    /// </summary>
    Verified,

    /// <summary>
    /// The receipt belongs to a different transaction than the one requested.
    /// </summary>
    TransactionMismatch,

    /// <summary>
    /// The signature over the root computed from the proof is not valid for the signing node's key.
    /// </summary>
    InvalidSignature,

    /// <summary>
    /// The signing node's certificate was not endorsed by the ledger service identity.
    /// </summary>
    UntrustedNode
}

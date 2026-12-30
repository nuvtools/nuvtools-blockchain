namespace NuvTools.Blockchain;

/// <summary>
/// A ledger receipt: the cryptographic proof that a transaction is part of the ledger, and the result of verifying it.
/// </summary>
public class LedgerReceipt
{
    /// <summary>
    /// The transaction the receipt was issued for.
    /// </summary>
    public required string TransactionId { get; init; }

    /// <summary>
    /// The position of the transaction in the ledger: its sequence number, the closest equivalent to a block number.
    /// </summary>
    public required long SequenceNumber { get; init; }

    /// <summary>
    /// The hash of the transaction in the ledger (hex, lowercase): the leaf of the ledger's Merkle tree.
    /// </summary>
    public required string TransactionHash { get; init; }

    /// <summary>
    /// The Merkle root computed from the proof (hex, lowercase): the value the signing node signed.
    /// </summary>
    public required string RootHash { get; init; }

    /// <summary>
    /// The identifier of the ledger node that signed the root.
    /// </summary>
    public required string NodeId { get; init; }

    /// <summary>
    /// The outcome of verifying the receipt.
    /// </summary>
    public required LedgerReceiptVerification Verification { get; init; }

    /// <summary>
    /// Whether the receipt proves the transaction.
    /// </summary>
    public bool IsVerified => Verification == LedgerReceiptVerification.Verified;
}

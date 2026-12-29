namespace NuvTools.Blockchain;

/// <summary>
/// Defines the contract for blockchain ledger operations.
/// </summary>
public interface ILedgerService
{
    /// <summary>
    /// Writes an entry to the ledger.
    /// </summary>
    /// <typeparam name="T">The type of the entry content.</typeparam>
    /// <param name="entry">The entry to write.</param>
    /// <param name="collectionId">Optional collection/sub-ledger identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The transaction ID of the written entry.</returns>
    Task<string> WriteAsync<T>(T entry, string? collectionId = null, CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>
    /// Reads an entry from the ledger.
    /// </summary>
    /// <typeparam name="T">The type of the entry content.</typeparam>
    /// <param name="transactionId">The transaction ID to read.</param>
    /// <param name="collectionId">Optional collection/sub-ledger identifier.</param>
    /// <param name="maxRetries">Maximum retry attempts for pending entries.</param>
    /// <param name="delayMilliseconds">Base delay between retries in milliseconds.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ledger entry if found; otherwise, null.</returns>
    Task<LedgerEntry<T>?> ReadAsync<T>(
        string transactionId,
        string? collectionId = null,
        int maxRetries = 10,
        int delayMilliseconds = 500,
        CancellationToken cancellationToken = default)
        where T : class;

    /// <summary>
    /// Gets the state of a transaction in the ledger.
    /// </summary>
    /// <param name="transactionId">The transaction ID to check.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// <see cref="LedgerTransactionState.Committed"/> or <see cref="LedgerTransactionState.Pending"/> as reported by the
    /// ledger; <see cref="LedgerTransactionState.NotFound"/> when the ledger does not know the transaction. Failures to
    /// reach the ledger are thrown, never reported as a state.
    /// </returns>
    Task<LedgerTransactionState> GetTransactionStateAsync(string transactionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the receipt of a committed transaction and verifies it.
    /// </summary>
    /// <param name="transactionId">The transaction ID.</param>
    /// <param name="maxRetries">Maximum retry attempts while the ledger is still preparing the receipt.</param>
    /// <param name="delayMilliseconds">Base delay between retries in milliseconds.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// The receipt with its verification outcome; null when the ledger has no receipt for the transaction (not found or
    /// not committed yet). Failures to reach the ledger are thrown.
    /// </returns>
    Task<LedgerReceipt?> GetReceiptAsync(
        string transactionId,
        int maxRetries = 10,
        int delayMilliseconds = 500,
        CancellationToken cancellationToken = default);
}

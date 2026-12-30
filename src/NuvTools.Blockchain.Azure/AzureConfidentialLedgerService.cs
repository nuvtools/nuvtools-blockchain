using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Security.ConfidentialLedger;
using Azure.Security.ConfidentialLedger.Certificate;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace NuvTools.Blockchain.Azure;

/// <summary>
/// Azure Confidential Ledger implementation of <see cref="ILedgerService"/>.
/// </summary>
public class AzureConfidentialLedgerService(IOptions<BlockchainSection> options) : ILedgerService
{
    private readonly Lazy<ConfidentialLedgerClient> _client = new(() =>
    {
        var settings = options.Value;
        var ledgerUri = new Uri(settings.LedgerEndpoint);
        return new ConfidentialLedgerClient(ledgerUri, new DefaultAzureCredential());
    });

    private ConfidentialLedgerClient Client => _client.Value;

    /// <summary>
    /// Service identity certificates by ledger id. The service is scoped, so the cache is shared: the identity only
    /// changes when the ledger is recovered, and a receipt that fails on a cached one is checked again with a fresh one.
    /// </summary>
    private static readonly ConcurrentDictionary<string, X509Certificate2> ServiceCertificates = new();

    /// <summary>The public Azure service that publishes each ledger's identity certificate.</summary>
    private static readonly Uri IdentityServiceEndpoint = new("https://identity.confidential-ledger.core.azure.com");

    /// <inheritdoc/>
    public async Task<LedgerTransactionState> GetTransactionStateAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);

        var response = await Client.GetTransactionStatusAsync(transactionId, NoThrow(cancellationToken));

        if (ConfidentialLedgerResponses.IsUnknownTransaction(response.Status))
            return LedgerTransactionState.NotFound;

        if (response.IsError)
            throw new RequestFailedException(response);

        return ConfidentialLedgerResponses.ParseTransactionState(response.Content);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Ask for a receipt only after <see cref="GetTransactionStateAsync"/> reports the transaction committed: the ledger
    /// issues receipts for committed transactions only.
    /// </remarks>
    public async Task<LedgerReceipt?> GetReceiptAsync(
        string transactionId,
        int maxRetries = 10,
        int delayMilliseconds = 500,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var response = await Client.GetReceiptAsync(transactionId, NoThrow(cancellationToken));

            if (ConfidentialLedgerResponses.IsUnknownTransaction(response.Status))
                return null;

            if (response.IsError)
                throw new RequestFailedException(response);

            using var json = JsonDocument.Parse(response.Content);
            var root = json.RootElement;

            if (root.TryGetProperty("state", out var state) && state.GetString() == "Loading")
            {
                if (attempt == maxRetries)
                    throw new TimeoutException($"Receipt of transaction {transactionId} still in 'Loading' state after {maxRetries} retries.");

                await Task.Delay(delayMilliseconds * attempt, cancellationToken);
                continue;
            }

            var receipt = root.GetProperty("receipt");
            var result = ConfidentialLedgerReceiptVerifier.Verify(receipt, transactionId,
                await GetServiceCertificateAsync(refresh: false, cancellationToken));

            return result.Verification == LedgerReceiptVerification.UntrustedNode
                ? ConfidentialLedgerReceiptVerifier.Verify(receipt, transactionId, await GetServiceCertificateAsync(refresh: true, cancellationToken))
                : result;
        }

        // This should never be reached, but required for compiler
        throw new InvalidOperationException($"Receipt of transaction {transactionId} retrieval failed unexpectedly.");
    }

    /// <summary>The ledger service identity, from the Azure identity service (public, no credential).</summary>
    private async Task<X509Certificate2> GetServiceCertificateAsync(bool refresh, CancellationToken cancellationToken)
    {
        var ledgerId = ConfidentialLedgerResponses.LedgerIdFrom(options.Value.LedgerEndpoint);

        if (!refresh && ServiceCertificates.TryGetValue(ledgerId, out var cached))
            return cached;

        var response = await new ConfidentialLedgerCertificateClient(IdentityServiceEndpoint)
            .GetLedgerIdentityAsync(ledgerId, new RequestContext { CancellationToken = cancellationToken });

        using var json = JsonDocument.Parse(response.Content);
        var certificate = X509Certificate2.CreateFromPem(json.RootElement.GetProperty("ledgerTlsCertificate").GetString()!);

        ServiceCertificates[ledgerId] = certificate;
        return certificate;
    }

    /// <summary>Error answers come back as responses, so 404/400 become results instead of exceptions.</summary>
    private static RequestContext NoThrow(CancellationToken cancellationToken)
        => new() { ErrorOptions = ErrorOptions.NoThrow, CancellationToken = cancellationToken };

    /// <inheritdoc/>
    public async Task<string> WriteAsync<T>(T entry, string? collectionId = null, CancellationToken cancellationToken = default) where T : class
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        var ledgerEntryBase = new LedgerEntryBase<T> { Content = entry, CommitTimeUtc = DateTime.UtcNow };
        var entryJson = JsonSerializer.Serialize(ledgerEntryBase);

        var payload = new { contents = entryJson };

        var postOperation = await Client.PostLedgerEntryAsync(
            WaitUntil.Completed,
            RequestContent.Create(payload), collectionId
        );

        return postOperation.Id;
    }

    /// <inheritdoc/>
    public async Task<LedgerEntry<T>?> ReadAsync<T>(
        string transactionId,
        string? collectionId = null,
        int maxRetries = 10,
        int delayMilliseconds = 500,
        CancellationToken cancellationToken = default) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transactionId);

        for (var attempt = 1; attempt <= maxRetries; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var response = await Client.GetLedgerEntryAsync(transactionId, collectionId);

            using var json = JsonDocument.Parse(response.Content);
            var entry = json.RootElement;

            if (entry.TryGetProperty("state", out var state) && state.GetString() == "Loading")
            {
                if (attempt == maxRetries)
                    throw new TimeoutException($"Ledger entry {transactionId} still in 'Loading' state after {maxRetries} retries.");

                await Task.Delay(delayMilliseconds * attempt, cancellationToken);
                continue;
            }

            entry = entry.GetProperty("entry");

            var txId = entry.GetProperty("transactionId").GetString()!;

            entry.TryGetProperty("collectionId", out var c);
            var entryCollectionId = c.ValueKind == JsonValueKind.String ? c.GetString() : null;

            var contentJson = entry.GetProperty("contents").GetString()!;
            var ledgerEntryBase = JsonSerializer.Deserialize<LedgerEntryBase<T>>(contentJson);

            return ledgerEntryBase is null
                ? null
                : new LedgerEntry<T>
                {
                    TransactionId = txId,
                    CollectionId = entryCollectionId,
                    Content = ledgerEntryBase.Content,
                    CommitTimeUtc = ledgerEntryBase.CommitTimeUtc,
                };
        }

        // This should never be reached, but required for compiler
        throw new InvalidOperationException($"Ledger entry {transactionId} retrieval failed unexpectedly.");
    }
}

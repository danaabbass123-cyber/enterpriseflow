using System.Collections.Concurrent;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using EnterpriseFlow.Application.Tasks;

namespace EnterpriseFlow.Infrastructure.Storage;

// The real plug: Azure Blob Storage. Locally it talks to Azurite (Docker); in production to Azure. Same code.
public sealed class BlobFileStorage(BlobServiceClient service) : IFileStorage
{
    public const string ContainerName = "attachments";
    private readonly BlobContainerClient _container = service.GetBlobContainerClient(ContainerName);
    private int _containerReady;

    public static BlobFileStorage Create(string connectionString) => new(new BlobServiceClient(connectionString));

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        await EnsureContainerAsync(ct);
        await _container.GetBlobClient(key).UploadAsync(content,
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, ct);
    }

    public async Task<Stream?> OpenReadAsync(string key, CancellationToken ct)
    {
        try
        {
            return await _container.GetBlobClient(key).OpenReadAsync(cancellationToken: ct); // streamed, not loaded at once
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken ct) =>
        await _container.GetBlobClient(key).DeleteIfExistsAsync(cancellationToken: ct);

    // The container is PRIVATE (PublicAccessType.None): no file can be reached without going through our API.
    private async Task EnsureContainerAsync(CancellationToken ct)
    {
        if (Volatile.Read(ref _containerReady) == 1) return;
        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
        Volatile.Write(ref _containerReady, 1);
    }
}

// The test plug: files kept in memory. Used when no "Blobs" connection string exists (the Testing environment).
public sealed class InMemoryFileStorage : IFileStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _files = new();

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, ct);
        _files[key] = copy.ToArray();
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken ct) =>
        Task.FromResult<Stream?>(_files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes, writable: false) : null);

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        _files.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
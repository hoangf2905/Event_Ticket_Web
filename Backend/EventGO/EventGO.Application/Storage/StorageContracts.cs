namespace EventGO.Application.Storage;

public sealed record UploadedFileResponse(
    Guid Id,
    string OriginalFileName,
    string ContentType,
    long SizeBytes,
    string Url);

public enum FileUploadError
{
    None,
    InvalidFile,
    FileTooLarge,
    StorageUnavailable
}

public sealed record FileUploadResult(
    UploadedFileResponse? Data,
    FileUploadError Error,
    string? ErrorMessage = null);

public sealed record FileDownloadResult(
    Stream Content,
    string ContentType,
    string FileName) : IAsyncDisposable, IDisposable
{
    public void Dispose() => Content.Dispose();

    public ValueTask DisposeAsync() => Content.DisposeAsync();
}

public sealed record StoredObjectData(
    Stream Content,
    string? ContentType);

public interface IObjectStorageService
{
    string ProviderName { get; }

    string DefaultBucketName { get; }

    Task UploadAsync(
        string bucketName,
        string objectKey,
        Stream content,
        long sizeBytes,
        string contentType,
        CancellationToken cancellationToken = default);

    Task<StoredObjectData?> GetAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default);
}

public interface IFileStorageService
{
    Task<FileUploadResult> UploadImageAsync(
        Guid uploaderUserId,
        string purpose,
        Stream content,
        string originalFileName,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken = default);

    Task<FileDownloadResult?> GetPublicImageAsync(
        Guid fileId,
        CancellationToken cancellationToken = default);
}

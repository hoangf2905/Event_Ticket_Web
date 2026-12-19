using System.Collections.Concurrent;
using EventGO.Application.Storage;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;

namespace EventGO.Infrastructure.Storage;

public sealed class MinioObjectStorageService : IObjectStorageService
{
    private readonly IMinioClient _minioClient;
    private readonly MinioOptions _options;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _bucketLocks = new();
    private readonly ConcurrentDictionary<string, bool> _verifiedBuckets = new();

    public MinioObjectStorageService(IMinioClient minioClient, IOptions<MinioOptions> options)
    {
        _minioClient = minioClient;
        _options = options.Value;
    }

    public string ProviderName => "MinIO";

    public string DefaultBucketName => _options.BucketName;

    public async Task UploadAsync(
        string bucketName,
        string objectKey,
        Stream content,
        long sizeBytes,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        await EnsureBucketExistsAsync(bucketName, cancellationToken);

        if (content.CanSeek)
        {
            content.Position = 0;
        }

        var args = new PutObjectArgs()
            .WithBucket(bucketName)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(sizeBytes)
            .WithContentType(contentType);

        await _minioClient.PutObjectAsync(args, cancellationToken);
    }

    public async Task<StoredObjectData?> GetAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        var buffer = new MemoryStream();
        try
        {
            var stat = await _minioClient.StatObjectAsync(
                new StatObjectArgs()
                    .WithBucket(bucketName)
                    .WithObject(objectKey),
                cancellationToken);

            var args = new GetObjectArgs()
                .WithBucket(bucketName)
                .WithObject(objectKey)
                .WithCallbackStream(async (stream, ct) =>
                {
                    await stream.CopyToAsync(buffer, ct);
                });

            await _minioClient.GetObjectAsync(args, cancellationToken);
            buffer.Position = 0;
            return new StoredObjectData(buffer, stat.ContentType);
        }
        catch (ObjectNotFoundException)
        {
            await buffer.DisposeAsync();
            return null;
        }
        catch (BucketNotFoundException)
        {
            await buffer.DisposeAsync();
            return null;
        }
        catch
        {
            await buffer.DisposeAsync();
            throw;
        }
    }

    public async Task DeleteAsync(
        string bucketName,
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _minioClient.RemoveObjectAsync(
                new RemoveObjectArgs()
                    .WithBucket(bucketName)
                    .WithObject(objectKey),
                cancellationToken);
        }
        catch (ObjectNotFoundException)
        {
        }
        catch (BucketNotFoundException)
        {
        }
    }

    private async Task EnsureBucketExistsAsync(
        string bucketName,
        CancellationToken cancellationToken)
    {
        if (_verifiedBuckets.ContainsKey(bucketName))
        {
            return;
        }

        var bucketLock = _bucketLocks.GetOrAdd(bucketName, _ => new SemaphoreSlim(1, 1));
        await bucketLock.WaitAsync(cancellationToken);
        try
        {
            if (_verifiedBuckets.ContainsKey(bucketName))
            {
                return;
            }

            var exists = await _minioClient.BucketExistsAsync(
                new BucketExistsArgs().WithBucket(bucketName),
                cancellationToken);

            if (!exists)
            {
                await _minioClient.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(bucketName),
                    cancellationToken);
            }

            _verifiedBuckets[bucketName] = true;
        }
        finally
        {
            bucketLock.Release();
        }
    }
}

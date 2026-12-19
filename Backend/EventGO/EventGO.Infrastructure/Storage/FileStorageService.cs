using System.Net.Sockets;
using EventGO.Application.Storage;
using EventGO.Domain.Entities;
using EventGO.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Minio.Exceptions;

namespace EventGO.Infrastructure.Storage;

public sealed class FileStorageService : IFileStorageService
{
    public const long MaxImageSizeBytes = 10 * 1024 * 1024; // 10 MB

    private static readonly Dictionary<string, string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".jpg"] = "image/jpeg",
            [".jpeg"] = "image/jpeg",
            [".png"] = "image/png",
            [".webp"] = "image/webp",
            [".gif"] = "image/gif"
        };

    private static readonly HashSet<string> AllowedContentTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "image/jpeg",
            "image/jpg",
            "image/png",
            "image/webp",
            "image/gif"
        };

    private readonly EventGoDbContext _dbContext;
    private readonly IObjectStorageService _objectStorage;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<FileStorageService> _logger;

    public FileStorageService(
        EventGoDbContext dbContext,
        IObjectStorageService objectStorage,
        TimeProvider timeProvider,
        ILogger<FileStorageService> logger)
    {
        _dbContext = dbContext;
        _objectStorage = objectStorage;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<FileUploadResult> UploadImageAsync(
        Guid uploaderUserId,
        string purpose,
        Stream content,
        string originalFileName,
        string contentType,
        long sizeBytes,
        CancellationToken cancellationToken = default)
    {
        if (sizeBytes <= 0)
        {
            return new(null, FileUploadError.InvalidFile, "Tệp ảnh trống.");
        }

        if (sizeBytes > MaxImageSizeBytes)
        {
            return new(
                null,
                FileUploadError.FileTooLarge,
                "Kích thước ảnh tối đa là 10MB.");
        }

        var safeFileName = Path.GetFileName(originalFileName)?.Trim() ?? string.Empty;
        var extension = Path.GetExtension(safeFileName);
        if (string.IsNullOrEmpty(extension)
            || !AllowedExtensions.TryGetValue(extension, out var canonicalContentType))
        {
            return new(
                null,
                FileUploadError.InvalidFile,
                "Chỉ hỗ trợ định dạng ảnh JPG, JPEG, PNG, WEBP hoặc GIF.");
        }

        if (!string.IsNullOrWhiteSpace(contentType)
            && !AllowedContentTypes.Contains(contentType.Trim()))
        {
            return new(
                null,
                FileUploadError.InvalidFile,
                "Loại tệp MIME không hợp lệ cho ảnh.");
        }

        await using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length == 0)
        {
            return new(null, FileUploadError.InvalidFile, "Tệp ảnh trống.");
        }

        if (buffer.Length > MaxImageSizeBytes)
        {
            return new(
                null,
                FileUploadError.FileTooLarge,
                "Kích thước ảnh tối đa là 10MB.");
        }

        var detectedType = DetectImageContentType(buffer);
        if (detectedType is null)
        {
            return new(
                null,
                FileUploadError.InvalidFile,
                "Nội dung tệp không phải là ảnh hợp lệ.");
        }

        var folder = NormalizePurpose(purpose);
        var now = _timeProvider.GetUtcNow();
        var fileId = Guid.NewGuid();
        var objectKey = $"events/{folder}/{now:yyyy/MM}/{fileId:N}{extension.ToLowerInvariant()}";
        var bucketName = _objectStorage.DefaultBucketName;

        buffer.Position = 0;
        try
        {
            await _objectStorage.UploadAsync(
                bucketName,
                objectKey,
                buffer,
                buffer.Length,
                detectedType ?? canonicalContentType,
                cancellationToken);
        }
        catch (Exception ex) when (IsStorageConnectionException(ex))
        {
            _logger.LogError(ex, "Không thể tải ảnh lên MinIO bucket {BucketName}.", bucketName);
            return new(
                null,
                FileUploadError.StorageUnavailable,
                "Không thể kết nối đến dịch vụ lưu trữ ảnh MinIO. Vui lòng kiểm tra MinIO server.");
        }

        var storedFile = new StoredFile
        {
            Id = fileId,
            StorageProvider = _objectStorage.ProviderName,
            BucketName = bucketName,
            StorageKey = objectKey,
            OriginalFileName = safeFileName.Length > 255 ? safeFileName[..255] : safeFileName,
            ContentType = detectedType ?? canonicalContentType,
            SizeBytes = buffer.Length,
            UploadedByUserId = uploaderUserId,
            CreatedAt = now
        };

        _dbContext.StoredFiles.Add(storedFile);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await _objectStorage.DeleteAsync(bucketName, objectKey, CancellationToken.None);
            }
            catch
            {
                // Best-effort cleanup if DB persistence fails.
            }

            throw;
        }

        return new(
            new UploadedFileResponse(
                storedFile.Id,
                storedFile.OriginalFileName,
                storedFile.ContentType,
                storedFile.SizeBytes,
                $"/api/files/{storedFile.Id}"),
            FileUploadError.None);
    }

    public async Task<FileDownloadResult?> GetPublicImageAsync(
        Guid fileId,
        CancellationToken cancellationToken = default)
    {
        var storedFile = await _dbContext.StoredFiles
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == fileId, cancellationToken);

        if (storedFile is null
            || !storedFile.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Tài liệu pháp lý của sự kiện (giấy phép...) không được phục vụ công khai qua endpoint ảnh.
        var isEventDocument = await _dbContext.EventDocuments
            .AsNoTracking()
            .AnyAsync(x => x.StoredFileId == fileId, cancellationToken);
        if (isEventDocument)
        {
            return null;
        }

        var objectData = await _objectStorage.GetAsync(
            storedFile.BucketName,
            storedFile.StorageKey,
            cancellationToken);

        if (objectData is null)
        {
            return null;
        }

        return new FileDownloadResult(
            objectData.Content,
            storedFile.ContentType,
            storedFile.OriginalFileName);
    }

    private static string NormalizePurpose(string? purpose) =>
        purpose?.Trim().ToLowerInvariant() switch
        {
            "covers" or "cover" => "covers",
            "details" or "detail" or "gallery" => "details",
            _ => "general"
        };

    private static bool IsStorageConnectionException(Exception ex) =>
        ex is MinioException
            or HttpRequestException
            or SocketException
            or TimeoutException;

    private static string? DetectImageContentType(MemoryStream stream)
    {
        var length = (int)Math.Min(12, stream.Length);
        if (length < 4)
        {
            return null;
        }

        Span<byte> header = stackalloc byte[12];
        stream.Position = 0;
        var read = stream.Read(header[..length]);
        if (read < 4)
        {
            return null;
        }

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (read >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return "image/png";
        }

        // GIF: GIF87a or GIF89a
        if (read >= 6
            && header[0] == (byte)'G' && header[1] == (byte)'I' && header[2] == (byte)'F'
            && header[3] == (byte)'8' && (header[4] == (byte)'7' || header[4] == (byte)'9')
            && header[5] == (byte)'a')
        {
            return "image/gif";
        }

        // WEBP: RIFF....WEBP
        if (read >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
        {
            return "image/webp";
        }

        return null;
    }
}

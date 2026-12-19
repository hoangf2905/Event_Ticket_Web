using EventGO.API.Contracts;
using EventGO.API.Extensions;
using EventGO.Application.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventGO.API.Controllers;

[ApiController]
[ProducesErrorResponseType(typeof(void))]
[Authorize]
[Route("api/files")]
public sealed class FilesController : ControllerBase
{
    public const int MaxBatchSize = 20;

    private readonly IFileStorageService _fileStorageService;

    public FilesController(IFileStorageService fileStorageService)
    {
        _fileStorageService = fileStorageService;
    }

    /// <summary>
    /// Tải 1 ảnh (ảnh bìa hoặc ảnh chi tiết sự kiện) lên MinIO.
    /// </summary>
    [HttpPost("images")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    [ProducesResponseType(typeof(UploadedFileResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> UploadImage(
        IFormFile? file,
        [FromQuery] string? purpose,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (file is null || file.Length == 0)
        {
            return BadRequest(new MessageResponse("Vui lòng chọn tệp ảnh để tải lên."));
        }

        await using var stream = file.OpenReadStream();
        var result = await _fileStorageService.UploadImageAsync(
            userId,
            purpose ?? "general",
            stream,
            file.FileName,
            file.ContentType,
            file.Length,
            cancellationToken);

        return result.Error switch
        {
            FileUploadError.None => StatusCode(StatusCodes.Status201Created, result.Data),
            FileUploadError.StorageUnavailable => StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new MessageResponse(result.ErrorMessage ?? "Dịch vụ lưu trữ MinIO tạm thời không khả dụng.")),
            _ => BadRequest(new MessageResponse(result.ErrorMessage ?? "Tệp ảnh không hợp lệ."))
        };
    }

    /// <summary>
    /// Tải nhiều ảnh (ảnh chi tiết, sơ đồ chỗ ngồi...) lên MinIO.
    /// </summary>
    [HttpPost("images/batch")]
    [RequestSizeLimit(100 * 1024 * 1024)]
    [ProducesResponseType(typeof(List<UploadedFileResponse>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(MessageResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> UploadImagesBatch(
        List<IFormFile>? files,
        [FromQuery] string? purpose,
        CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } userId)
        {
            return Unauthorized();
        }

        if (files is null || files.Count == 0)
        {
            return BadRequest(new MessageResponse("Vui lòng chọn ít nhất một tệp ảnh."));
        }

        if (files.Count > MaxBatchSize)
        {
            return BadRequest(new MessageResponse($"Chỉ được tải tối đa {MaxBatchSize} ảnh mỗi lần."));
        }

        var uploaded = new List<UploadedFileResponse>(files.Count);
        foreach (var file in files)
        {
            if (file.Length == 0)
            {
                return BadRequest(new MessageResponse($"Tệp \"{file.FileName}\" bị trống."));
            }

            await using var stream = file.OpenReadStream();
            var result = await _fileStorageService.UploadImageAsync(
                userId,
                purpose ?? "details",
                stream,
                file.FileName,
                file.ContentType,
                file.Length,
                cancellationToken);

            if (result.Error != FileUploadError.None)
            {
                return result.Error == FileUploadError.StorageUnavailable
                    ? StatusCode(
                        StatusCodes.Status503ServiceUnavailable,
                        new MessageResponse(result.ErrorMessage ?? "Dịch vụ lưu trữ MinIO tạm thời không khả dụng."))
                    : BadRequest(new MessageResponse(
                        $"{file.FileName}: {result.ErrorMessage ?? "Tệp ảnh không hợp lệ."}"));
            }

            uploaded.Add(result.Data!);
        }

        return StatusCode(StatusCodes.Status201Created, uploaded);
    }

    /// <summary>
    /// Lấy ảnh đã lưu trên MinIO để hiển thị trên giao diện.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("{fileId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetImage(Guid fileId, CancellationToken cancellationToken)
    {
        var result = await _fileStorageService.GetPublicImageAsync(fileId, cancellationToken);
        if (result is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=86400";
        return File(result.Content, result.ContentType);
    }
}

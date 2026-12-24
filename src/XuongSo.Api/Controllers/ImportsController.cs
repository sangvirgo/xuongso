using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using XuongSo.Api.Reporting;
using XuongSo.Infrastructure.Spreadsheets;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/import")]
[Authorize(Policy = ReportingRegistration.ImportPermission)]
[Consumes("multipart/form-data")]
[RequestSizeLimit(6 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 5 * 1024 * 1024)]
public sealed class ImportsController(WorkbookImporter importer) : ControllerBase
{
    [HttpPost("catalog")]
    public Task<IActionResult> Catalog(IFormFile file, CancellationToken cancellationToken) =>
        ImportAsync(WorkbookImportKind.Catalog, file, cancellationToken);

    [HttpPost("workers")]
    public Task<IActionResult> Workers(IFormFile file, CancellationToken cancellationToken) =>
        ImportAsync(WorkbookImportKind.Workers, file, cancellationToken);

    [HttpPost("bom")]
    public Task<IActionResult> Bom(IFormFile file, CancellationToken cancellationToken) =>
        ImportAsync(WorkbookImportKind.Bom, file, cancellationToken);

    private async Task<IActionResult> ImportAsync(
        WorkbookImportKind kind, IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length is 0 or > 5 * 1024 * 1024)
        {
            return Problem(statusCode: 400, title: "Cần tệp XLSX có dữ liệu, tối đa 5 MB.");
        }

        await using var stream = file.OpenReadStream();
        var result = await importer.ImportAsync(kind, stream, cancellationToken);
        if (result.Errors.Count > 0)
        {
            return UnprocessableEntity(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Title = "Tệp có dòng không hợp lệ, chưa nhập dữ liệu nào.",
                Extensions = { ["errors"] = result.Errors }
            });
        }

        return Ok(new { result.ImportedRows });
    }
}

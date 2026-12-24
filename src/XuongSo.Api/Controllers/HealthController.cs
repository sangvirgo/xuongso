using Microsoft.AspNetCore.Mvc;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("health/live")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    public ActionResult<Liveness> Get() => new Liveness("ok");

    public sealed record Liveness(string Status);
}

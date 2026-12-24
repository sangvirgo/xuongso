using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Security;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Security;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    ProductionDbContext db,
    IConfiguration configuration,
    TimeProvider clock) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResult>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var tokens = new LocalTokens(configuration, clock);
        if (tokens.SigningKey is null)
        {
            return Problem(statusCode: 503, title: "Local login is unavailable.");
        }

        var user = await users.FindByNameAsync(request.Username);
        if (user is null || !(await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true)).Succeeded)
        {
            return Problem(statusCode: 401, title: "Invalid username or password.");
        }

        var permissions = await (
            from role in db.UserRoles
            join grant in db.RolePermissions on role.RoleId equals grant.RoleId
            where role.UserId == user.Id
            select grant.PermissionCode).Distinct().OrderBy(code => code).ToListAsync(cancellationToken);

        var expires = clock.GetUtcNow().AddHours(1);
        return new LoginResult(tokens.Create(user, permissions, expires), user.UserName!, permissions, user.LineId, expires);
    }

    public sealed record LoginRequest(
        [Required, StringLength(256)] string Username,
        [Required, StringLength(256)] string Password);

    public sealed record LoginResult(
        string AccessToken, string Username, IReadOnlyList<string> Permissions, int? LineId, DateTimeOffset ExpiresAt);
}

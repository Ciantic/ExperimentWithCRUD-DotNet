using System.ComponentModel.DataAnnotations;
using Common.Authorization;
using Common.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using UserService.Models;

namespace UserService.Controllers;

/// <summary>Authentication endpoints for application users.</summary>
[ApiController]
[Route("api/users")]
public sealed class UserController(
    SignInManager<User> signInManager,
    UserDbContext dbContext) : ControllerBase
{
    /// <summary>Authenticates a user with username and password and issues an auth cookie.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    [EndpointName("userLogin")]
    [Throws<AlreadyLoggedInException>]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LoginAsync([FromBody] LoginRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (User.Identity?.IsAuthenticated == true)
        {
            throw new AlreadyLoggedInException();
        }

        var result = await signInManager.PasswordSignInAsync(
            request.Username,
            request.Password,
            request.RememberMe,
            lockoutOnFailure: false);

        return result.Succeeded ? Ok() : Unauthorized();
    }

    /// <summary>Signs out the current user and clears the auth cookie.</summary>
    [Authorize]
    [HttpPost("logout")]
    [EndpointName("userLogout")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> LogoutAsync()
    {
        await signInManager.SignOutAsync();
        return Ok();
    }

    /// <summary>Returns the currently authenticated user.</summary>
    [Authorize]
    [HttpGet("me")]
    [EndpointName("userMe")]
    [ProducesResponseType<LoggedInUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetLoggedInUserAsync(CancellationToken cancellationToken)
    {
        var user = await signInManager.UserManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var permissions = User.FindAll(Permissions.ClaimType)
            .Select(claim => claim.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var memberships = await dbContext.Memberships
            .AsNoTracking()
            .Where(membership => membership.UserId == user.Id)
            .Select(membership => new MembershipPermissionsResponse
            {
                TenantId = membership.TenantId,
                Permissions = membership.Permissions,
            })
            .ToListAsync(cancellationToken);

        return Ok(new LoggedInUserResponse
        {
            Id = user.Id,
            Username = user.UserName,
            Email = user.Email,
            DisplayName = user.DisplayName,
            Permissions = permissions,
            Memberships = memberships,
        });
    }
}

/// <summary>Summary of the currently authenticated user.</summary>
public sealed record LoggedInUserResponse
{
    public required Guid Id { get; init; }

    public string? Username { get; init; }

    public string? Email { get; init; }

    public string? DisplayName { get; init; }

    public IReadOnlyList<string> Permissions { get; init; } = [];

    public IReadOnlyList<MembershipPermissionsResponse> Memberships { get; init; } = [];
}

/// <summary>Permissions granted to the user within a specific tenant.</summary>
public sealed record MembershipPermissionsResponse
{
    public required TenantId TenantId { get; init; }

    public IReadOnlyList<string> Permissions { get; init; } = [];
}

/// <summary>Credentials for <see cref="UserController.LoginAsync"/>.</summary>
public sealed record LoginRequest
{
    [Required]
    public required string Username { get; init; }

    [Required]
    public required string Password { get; init; }

    public bool RememberMe { get; init; }
}

/// <summary>Thrown when an authenticated user attempts to log in again.</summary>
[ApiError(StatusCodes.Status409Conflict, "already_logged_in")]
public sealed class AlreadyLoggedInException()
    : ApiException(StatusCodes.Status409Conflict, "already_logged_in", "User is already logged in.");

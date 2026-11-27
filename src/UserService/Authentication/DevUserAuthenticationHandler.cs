using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UserService.Models;

namespace UserService.Authentication;

/// <summary>
/// Development-only authentication. The caller identifies a user with the
/// <see cref="UserHeader"/> header (user name or id), and the request principal
/// is built from that user's Identity claims, including global permissions.
/// Never register this in a production host.
/// </summary>
internal sealed class DevUserAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    UserManager<User> users,
    IUserClaimsPrincipalFactory<User> principalFactory)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "DevUser";
    public const string UserHeader = "X-User";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var header))
        {
            return AuthenticateResult.NoResult();
        }

        var value = header.ToString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return AuthenticateResult.NoResult();
        }

        var user = Guid.TryParse(value, out var userId)
            ? await users.FindByIdAsync(userId.ToString())
            : await users.FindByNameAsync(value);

        if (user is null)
        {
            return AuthenticateResult.Fail("Unknown user.");
        }

        var principal = await principalFactory.CreateAsync(user);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }
}

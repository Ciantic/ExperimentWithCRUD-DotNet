using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Common.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UserService.Controllers;
using UserService.Models;

namespace UserService.Tests;

public sealed class UserControllerTests
{
    [Fact]
    public async Task LoginWithValidCredentialsSetsAuthCookieAndAuthenticatesSubsequentRequests()
    {
        await using var host = await CreateHostAsync();
        await host.CreateUserAsync("alice@acme.test", "P@ssword123!");

        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };

        var unauthenticated = await client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        var loginResponse = await client.PostAsJsonAsync("/api/users/login", new
        {
            username = "alice@acme.test",
            password = "P@ssword123!",
        });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);
        Assert.True(loginResponse.Headers.TryGetValues("Set-Cookie", out var cookies));
        Assert.Contains(cookies, static c => c.Contains(".AspNetCore.Identity.Application=", StringComparison.Ordinal));

        var authenticated = await client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.OK, authenticated.StatusCode);
        Assert.Equal("alice@acme.test", await authenticated.Content.ReadFromJsonAsync<string>());
    }

    [Fact]
    public async Task LoginWithInvalidPasswordReturnsUnauthorized()
    {
        await using var host = await CreateHostAsync();
        await host.CreateUserAsync("alice@acme.test", "P@ssword123!");

        using var client = new HttpClient { BaseAddress = host.BaseAddress };

        var response = await client.PostAsJsonAsync("/api/users/login", new
        {
            username = "alice@acme.test",
            password = "wrong-password",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LoginWithUnknownUserReturnsUnauthorized()
    {
        await using var host = await CreateHostAsync();

        using var client = new HttpClient { BaseAddress = host.BaseAddress };

        var response = await client.PostAsJsonAsync("/api/users/login", new
        {
            username = "nobody@acme.test",
            password = "P@ssword123!",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task LogoutClearsAuthCookieAndEndsAuthenticatedSession()
    {
        await using var host = await CreateHostAsync();
        await host.CreateUserAsync("alice@acme.test", "P@ssword123!");

        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };

        var loginResponse = await client.PostAsJsonAsync("/api/users/login", new
        {
            username = "alice@acme.test",
            password = "P@ssword123!",
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var logoutResponse = await client.PostAsync("/api/users/logout", content: null);
        Assert.Equal(HttpStatusCode.OK, logoutResponse.StatusCode);

        var afterLogout = await client.GetAsync("/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task GetLoggedInUserReturnsUnauthorizedWhenNotAuthenticated()
    {
        await using var host = await CreateHostAsync();

        using var client = new HttpClient { BaseAddress = host.BaseAddress };

        var response = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetLoggedInUserReturnsCurrentUserWhenAuthenticated()
    {
        await using var host = await CreateHostAsync();
        var tenant = await host.AddTenantAsync("Acme Oy");
        var user = await host.CreateUserAsync(
            "alice@acme.test",
            "P@ssword123!",
            displayName: "Alice",
            globalPermissions: ["invoice:query"]);
        await host.AddMembershipAsync(user, tenant, "invoice:insert", "invoice:patch");

        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };

        var loginResponse = await client.PostAsJsonAsync("/api/users/login", new
        {
            username = "alice@acme.test",
            password = "P@ssword123!",
        });
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var response = await client.GetAsync("/api/users/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<LoggedInUserResponse>();
        Assert.NotNull(payload);
        Assert.Equal(user.Id, payload.Id);
        Assert.Equal("alice@acme.test", payload.Username);
        Assert.Equal("alice@acme.test", payload.Email);
        Assert.Equal("Alice", payload.DisplayName);
        Assert.Equal(["invoice:query"], payload.Permissions);
        var membership = Assert.Single(payload.Memberships);
        Assert.Equal(tenant.Id, membership.TenantId);
        Assert.Equal(["invoice:insert", "invoice:patch"], membership.Permissions);
    }

    private static async Task<TestHost> CreateHostAsync()
    {
        var db = await UserTestDatabase.CreateAsync();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        builder.Services.AddDbContext<TestUserDbContext>(options =>
            options.UseNpgsql(db.DataSource, npgsql => npgsql.SetPostgresVersion(18, 0)));
        builder.Services.AddScoped<UserDbContext>(sp => sp.GetRequiredService<TestUserDbContext>());
        builder.Services.AddUserService<TestUserDbContext>();
        builder.Services.AddAuthorization();
        builder.Services.AddControllers();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseRouting();
        app.UseAuthorization();

        app.MapGet("/me", (HttpContext context) => Results.Ok(context.User.Identity?.Name))
            .RequireAuthorization();
        app.MapControllers();

        await app.StartAsync();
        return new TestHost(app, db);
    }

    private sealed class TestHost(WebApplication app, UserTestDatabase db) : IAsyncDisposable
    {
        public Uri BaseAddress { get; } = new(app.Urls.Single());

        public async Task<User> CreateUserAsync(
            string userName,
            string password,
            string? displayName = null,
            params string[] globalPermissions)
        {
            using var scope = app.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = new User
            {
                Id = Guid.CreateVersion7(),
                UserName = userName,
                Email = userName,
                DisplayName = displayName,
            };
            var result = await users.CreateAsync(user, password);
            Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(e => e.Description)));

            if (globalPermissions.Length > 0)
            {
                var claimResult = await users.AddClaimsAsync(
                    user,
                    globalPermissions.Select(p => new Claim(Permissions.ClaimType, p)));
                Assert.True(claimResult.Succeeded, string.Join(", ", claimResult.Errors.Select(e => e.Description)));
            }

            return user;
        }

        public Task<Tenant> AddTenantAsync(string name) => db.AddTenantAsync(name);

        public Task<Membership> AddMembershipAsync(User user, Tenant tenant, params string[] permissions) =>
            db.AddMembershipAsync(user, tenant, permissions);

        public async ValueTask DisposeAsync()
        {
            await app.DisposeAsync();
            await db.DisposeAsync();
        }
    }
}

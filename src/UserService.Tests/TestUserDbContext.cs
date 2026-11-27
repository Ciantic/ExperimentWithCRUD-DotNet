using Microsoft.EntityFrameworkCore;
using UserService;

namespace UserService.Tests;

/// <summary>Test context for the user model; hosts derive from <see cref="UserDbContext"/> the same way.</summary>
internal sealed class TestUserDbContext(DbContextOptions<TestUserDbContext> options) : UserDbContext(options);

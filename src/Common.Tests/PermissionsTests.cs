using Common.Authorization;
using System.Security.Claims;

namespace Common.Tests;

public sealed class PermissionsTests
{
    [Fact]
    public void NamesUseLowercaseEntityAndAction()
    {
        Assert.Equal("invoice:patch", Permissions.Patch("Invoice"));
        Assert.Equal("invoice:insert", Permissions.Insert("Invoice"));
    }

    [Fact]
    public void NamesCanBeDerivedFromTheEntityType()
    {
        Assert.Equal("invoicerow:patch", Permissions.Patch<InvoiceRow>());
        Assert.Equal("invoicerow:insert", Permissions.Insert<InvoiceRow>());
    }

    [Fact]
    public void PrincipalsExposeTheirGlobalPermissions()
    {
        var identity = new ClaimsIdentity(
            [new Claim(Permissions.ClaimType, "invoice:patch")],
            authenticationType: "test");
        var principal = new ClaimsPrincipal(identity);

        Assert.True(principal.HasPermission("Invoice:Patch"));
        Assert.False(principal.HasPermission(Permissions.Insert<Invoice>()));
    }

    private sealed record Invoice;

    private sealed record InvoiceRow;
}

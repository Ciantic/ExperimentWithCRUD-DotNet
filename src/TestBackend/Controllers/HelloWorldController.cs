using InvoiceService;
using InvoiceService.Models;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBackend.Controllers;

[ApiController]
[Route("[controller]")]
public sealed class HelloWorldController(DbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var customers = await dbContext.Set<Customer>().CountAsync(cancellationToken);
        return $"Hello World! Customers in the database: {customers}.";
    }
}

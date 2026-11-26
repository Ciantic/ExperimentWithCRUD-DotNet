using InvoiceService;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace TestBackend.Controllers;

[ApiController]
[Route("[controller]")]
public sealed class HelloWorldController(IInvoiceDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var customers = await dbContext.Customers.CountAsync(cancellationToken);
        return $"Hello World! Customers in the database: {customers}.";
    }
}

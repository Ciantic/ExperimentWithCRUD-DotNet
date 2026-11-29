using System.ComponentModel.DataAnnotations;
using Common.Errors;
using InvoiceService.Errors;
using InvoiceService.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace InvoiceService.Controllers;

/// <summary>Endpoint for finalizing and recording a sent invoice snapshot.</summary>
[ApiController]
[Authorize]
[Route("api/invoices")]
public sealed class InvoiceSendController(IInvoiceDbContext dbContext) : ControllerBase
{
    /// <summary>
    /// Validates that the target <see cref="Invoice"/> has all required fields,
    /// converts it into an <see cref="InvoiceSent"/> snapshot, and stores it.
    /// </summary>
    [HttpPost("send")]
    [EndpointName("invoiceSend")]
    [Throws<InvoiceIncompleteException>]
    [Throws<InvoiceNotFoundException>]
    [Throws<InvoiceAlreadySentException>]
    [ProducesResponseType<InvoiceSentId>(StatusCodes.Status201Created)]
    public async Task<IActionResult> SendAsync(
        [FromBody] InvoiceId invoiceId,
        CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Include(x => x.Customer)
            .Include(x => x.Seller)
            .Include(x => x.Rows)
            .FirstOrDefaultAsync(x => x.Id == invoiceId, cancellationToken)
            ?? throw new InvoiceNotFoundException(invoiceId.ToString());

        if (invoice.DeletedAt is not null)
        {
            throw new InvoiceIncompleteException("Deleted invoice cannot be sent.");
        }

        var invoiceSent = InvoiceSent.From(invoice);

        var validationResults = new List<ValidationResult>();
        if (!Validator.TryValidateObject(
            invoiceSent,
            new ValidationContext(invoiceSent),
            validationResults,
            validateAllProperties: true))
        {
            throw new InvoiceIncompleteException(
                string.Join(" ", validationResults.Select(r => r.ErrorMessage)));
        }

        dbContext.InvoiceSents.Add(invoiceSent);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            throw new InvoiceAlreadySentException();
        }

        return Created((string?)null, invoiceSent.Id);
    }
}

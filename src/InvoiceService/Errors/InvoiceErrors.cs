using Common.Errors;
using Microsoft.AspNetCore.Http;

namespace InvoiceService.Errors;

/// <summary>Thrown when a draft invoice is missing required fields or is deleted and cannot be sent.</summary>
[ApiError(StatusCodes.Status400BadRequest, "invoice_incomplete")]
public sealed class InvoiceIncompleteException(string message) : ApiException(message);

/// <summary>Thrown when the target invoice does not exist.</summary>
[ApiError(StatusCodes.Status404NotFound, "invoice_not_found")]
public sealed class InvoiceNotFoundException(string invoiceId)
    : ApiException($"Invoice '{invoiceId}' was not found.");

/// <summary>Thrown when an invoice has already been sent or violates a unique constraint.</summary>
[ApiError(StatusCodes.Status409Conflict, "invoice_already_sent")]
public sealed class InvoiceAlreadySentException()
    : ApiException("Invoice has already been sent or violates a unique constraint.");

using Expenses.Domain.Entities;

namespace Expenses.Application.Interfaces;

/// <summary>A purchase that carries an invoice code asked about, with what telling a person about it takes.</summary>
public sealed record InvoiceCarrier(long PurchaseId, int UserId, DateTime OccurredAt, decimal Amount, FiscalInvoice Fiscal);

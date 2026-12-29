using System.Security.Claims;
using CouplesConnect.Data;
using CouplesConnect.Data.Models;
using CouplesConnect.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CouplesConnect.Pages.Billing;

[Authorize(Roles = "User,Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class InvoiceModel(ApplicationDbContext context, SubscriptionPaymentService payments) : PageModel
{
    public PaymentRecord Invoice { get; private set; } = null!;
    public bool IsAdmin => User.IsInRole("Admin");

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await FindInvoiceAsync(id, cancellationToken);
        if (invoice is null) return NotFound();

        Invoice = invoice;
        return Page();
    }

    public async Task<IActionResult> OnPostCheckStatusAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await FindInvoiceAsync(id, cancellationToken);
        if (invoice is null) return NotFound();

        var result = await payments.ReconcileAsync(invoice.OrderReference, cancellationToken);
        var tone = result.Outcome switch
        {
            PaymentReconciliationOutcome.Paid => "success",
            PaymentReconciliationOutcome.Failed or PaymentReconciliationOutcome.Cancelled => "danger",
            _ => "info"
        };
        TempData["BillingMessage"] = result.Message;
        TempData["BillingTone"] = tone;
        return RedirectToPage(new { id });
    }

    private Task<PaymentRecord?> FindInvoiceAsync(Guid id, CancellationToken cancellationToken)
    {
        var query = context.SubscriptionPayments.AsNoTracking().Where(x => x.SubscriptionPaymentId == id);
        if (!IsAdmin)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Task.FromResult<PaymentRecord?>(null);

            query = query.Where(x => x.UserId == userId);
        }

        return PaymentRecord.SelectFrom(query).SingleOrDefaultAsync(cancellationToken);
    }
}

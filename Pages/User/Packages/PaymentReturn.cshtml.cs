using CouplesConnect.Data;
using CouplesConnect.Models;
using CouplesConnect.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CouplesConnect.Pages.User.Packages;

[Authorize(Roles = "User")]
public class PaymentReturnModel : PageModel
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SubscriptionPaymentService _payments;

    public PaymentReturnModel(ApplicationDbContext context, UserManager<ApplicationUser> userManager,
        SubscriptionPaymentService payments)
    {
        _context = context;
        _userManager = userManager;
        _payments = payments;
    }

    public async Task<IActionResult> OnGetAsync(string? orderReference, CancellationToken cancellationToken)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var invoice = await _context.SubscriptionPayments.AsNoTracking()
            .Where(x => x.OrderReference == orderReference && x.UserId == user.Id)
            .Select(x => new { x.SubscriptionPaymentId, x.OrderReference })
            .SingleOrDefaultAsync(cancellationToken);
        if (invoice is null)
        {
            TempData["Error"] = "The payment reference is invalid.";
            return RedirectToPage("/User/Packages/Index");
        }

        var result = await _payments.ReconcileAsync(invoice.OrderReference, cancellationToken);
        TempData["BillingMessage"] = result.Message;
        TempData["BillingTone"] = result.Outcome switch
        {
            PaymentReconciliationOutcome.Paid => "success",
            PaymentReconciliationOutcome.Failed or PaymentReconciliationOutcome.Cancelled => "danger",
            _ => "info"
        };
        return RedirectToPage("/Billing/Invoice", new { id = invoice.SubscriptionPaymentId });
    }
}

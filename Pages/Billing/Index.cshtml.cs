using System.Security.Claims;
using CouplesConnect.Data;
using CouplesConnect.Data.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CouplesConnect.Pages.Billing;

[Authorize(Roles = "User,Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class IndexModel(ApplicationDbContext context) : PageModel
{
    private const int PageSize = 25;

    public static IReadOnlyDictionary<string, string> Statuses { get; } = new Dictionary<string, string>
    {
        [SubscriptionPaymentStatuses.Pending] = "Awaiting payment",
        [SubscriptionPaymentStatuses.Paid] = "Paid",
        [SubscriptionPaymentStatuses.PaidRequiresReview] = "Paid · needs review",
        [SubscriptionPaymentStatuses.Failed] = "Payment failed",
        [SubscriptionPaymentStatuses.Cancelled] = "Payment cancelled"
    };

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    public bool IsAdmin => User.IsInRole("Admin");
    public int TotalPages { get; private set; }
    public int RecordCount { get; private set; }
    public List<PaymentRecord> Payments { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        var query = context.SubscriptionPayments.AsNoTracking();
        if (!IsAdmin)
        {
            if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Forbid();

            query = query.Where(x => x.UserId == userId);
        }

        if (Status is not null && Statuses.ContainsKey(Status))
            query = query.Where(x => x.Status == Status);
        else
            Status = null;

        Search = Search?.Trim();
        if (Search is { Length: > 256 })
            Search = Search[..256];
        if (!string.IsNullOrEmpty(Search))
        {
            var term = Search;
            var reference = term.StartsWith(PaymentRecord.InvoicePrefix, StringComparison.OrdinalIgnoreCase)
                ? term[PaymentRecord.InvoicePrefix.Length..]
                : term;
            var searchCustomer = IsAdmin;
            query = query.Where(x =>
                (reference != "" && x.OrderReference.Contains(reference)) ||
                (x.GatewayTransactionReference != null && x.GatewayTransactionReference.Contains(term)) ||
                (x.InvoicePackageName ?? x.Package.Name).Contains(term) ||
                (searchCustomer && ((x.InvoiceCustomerName ?? x.User.FullName).Contains(term) ||
                                    (x.InvoiceCustomerEmail ?? x.User.Email ?? "").Contains(term))));
        }

        RecordCount = await query.CountAsync(cancellationToken);
        TotalPages = Math.Max(1, (int)Math.Ceiling(RecordCount / (double)PageSize));
        PageNumber = Math.Clamp(PageNumber, 1, TotalPages);
        Payments = await PaymentRecord.SelectFrom(query
                .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.SubscriptionPaymentId)
                .Skip((PageNumber - 1) * PageSize).Take(PageSize))
            .ToListAsync(cancellationToken);
        return Page();
    }
}

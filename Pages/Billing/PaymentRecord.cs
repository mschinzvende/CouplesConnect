using CouplesConnect.Data.Models;

namespace CouplesConnect.Pages.Billing;

public sealed record PaymentRecord(
    Guid Id, string OrderReference, string? GatewayReference,
    string Customer, string? Email, string Package, int? Sessions, decimal Amount, string CurrencyCode,
    string Status, string? StatusMessage, DateTime IssuedAt, DateTime UpdatedAt, DateTime? PaidAt)
{
    public const string InvoicePrefix = "INV-";
    public string InvoiceNumber => InvoicePrefix + OrderReference;
    public string Total => FormatAmount(Amount);
    public string AmountReceived => FormatAmount(IsPaid ? Amount : 0m);
    public bool IsPaid => Status is SubscriptionPaymentStatuses.Paid or SubscriptionPaymentStatuses.PaidRequiresReview;
    public string InvoiceStatus => Status switch
    {
        SubscriptionPaymentStatuses.Paid or SubscriptionPaymentStatuses.PaidRequiresReview => "Paid",
        SubscriptionPaymentStatuses.Failed => "Payment failed",
        SubscriptionPaymentStatuses.Cancelled => "Payment cancelled",
        _ => "Awaiting payment"
    };

    public string StatusClass => Status switch
    {
        SubscriptionPaymentStatuses.Paid => "bg-success text-white",
        SubscriptionPaymentStatuses.PaidRequiresReview or SubscriptionPaymentStatuses.Pending => "bg-warning text-dark",
        _ => "bg-secondary text-white"
    };

    private string FormatAmount(decimal amount)
    {
        var currency = CurrencyCode switch { "840" => "USD", "924" => "ZWG", _ => CurrencyCode };
        return $"{currency} {amount:N2}";
    }

    public static IQueryable<PaymentRecord> SelectFrom(IQueryable<SubscriptionPayment> payments) =>
        payments.Select(x => new PaymentRecord(
            x.SubscriptionPaymentId, x.OrderReference, x.GatewayTransactionReference,
            x.InvoiceCustomerName ?? x.User.FullName, x.InvoiceCustomerEmail ?? x.User.Email,
            x.InvoicePackageName ?? x.Package.Name, x.InvoicedSessions, x.Amount, x.CurrencyCode,
            x.Status, x.StatusMessage, x.CreatedAt, x.UpdatedAt, x.PaidAt));
}

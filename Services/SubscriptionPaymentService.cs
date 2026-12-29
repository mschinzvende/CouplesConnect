using System.Data;
using CouplesConnect.Data;
using CouplesConnect.Data.Models;
using CouplesConnect.Models;
using Microsoft.EntityFrameworkCore;

namespace CouplesConnect.Services;

public class SubscriptionPaymentService
{
    private readonly ApplicationDbContext _context;
    private readonly ISmileAndPayClient _gateway;
    private readonly ILogger<SubscriptionPaymentService> _logger;

    public SubscriptionPaymentService(
        ApplicationDbContext context,
        ISmileAndPayClient gateway,
        ILogger<SubscriptionPaymentService> logger)
    {
        _context = context;
        _gateway = gateway;
        _logger = logger;
    }

    public async Task<PaymentReconciliationResult> ReconcileAsync(
        string orderReference,
        CancellationToken cancellationToken = default)
    {
        var payment = await _context.SubscriptionPayments
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.OrderReference == orderReference, cancellationToken);

        if (payment is null)
        {
            return new(PaymentReconciliationOutcome.NotFound, "Payment not found.");
        }

        if (payment.Status == SubscriptionPaymentStatuses.Paid)
        {
            return new(PaymentReconciliationOutcome.Paid, "Payment was already confirmed.");
        }

        SmileAndPayStatusResult gatewayStatus;
        try
        {
            gatewayStatus = await _gateway.CheckStatusAsync(payment.OrderReference, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            _logger.LogWarning(exception, "Unable to reconcile Smile & Pay order {OrderReference}", orderReference);
            return new(PaymentReconciliationOutcome.Unavailable,
                "We could not confirm the payment yet. Please try again shortly.");
        }

        if (gatewayStatus.OrderReference is not null &&
            !gatewayStatus.OrderReference.Equals(payment.OrderReference, StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Smile & Pay returned mismatched order reference {ReturnedReference} for {OrderReference}",
                gatewayStatus.OrderReference,
                orderReference);
            return new(PaymentReconciliationOutcome.Unavailable,
                "The gateway returned an invalid payment reference.");
        }

        if (gatewayStatus.Amount.HasValue && gatewayStatus.Amount.Value != payment.Amount)
        {
            _logger.LogWarning(
                "Smile & Pay amount mismatch for {OrderReference}: expected {Expected}, got {Actual}",
                orderReference,
                payment.Amount,
                gatewayStatus.Amount.Value);
            return new(PaymentReconciliationOutcome.Unavailable,
                "The confirmed payment amount does not match this package.");
        }

        if (gatewayStatus.CurrencyCode is not null &&
            !gatewayStatus.CurrencyCode.Equals(payment.CurrencyCode, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Smile & Pay currency mismatch for {OrderReference}: expected {Expected}, got {Actual}",
                orderReference,
                payment.CurrencyCode,
                gatewayStatus.CurrencyCode);
            return new(PaymentReconciliationOutcome.Unavailable,
                "The confirmed payment currency does not match this package.");
        }

        return gatewayStatus.State switch
        {
            SmileAndPayPaymentState.Paid => await ActivateSubscriptionAsync(
                payment.SubscriptionPaymentId,
                gatewayStatus.Message,
                gatewayStatus.TransactionReference,
                cancellationToken),
            SmileAndPayPaymentState.Pending => await UpdateStatusAsync(
                payment.SubscriptionPaymentId,
                SubscriptionPaymentStatuses.Pending,
                PaymentReconciliationOutcome.Pending,
                gatewayStatus.Message ?? "Payment is still pending.",
                gatewayStatus.TransactionReference,
                cancellationToken),
            SmileAndPayPaymentState.Cancelled => await UpdateStatusAsync(
                payment.SubscriptionPaymentId,
                SubscriptionPaymentStatuses.Cancelled,
                PaymentReconciliationOutcome.Cancelled,
                gatewayStatus.Message ?? "Payment was cancelled.",
                gatewayStatus.TransactionReference,
                cancellationToken),
            SmileAndPayPaymentState.Failed => await UpdateStatusAsync(
                payment.SubscriptionPaymentId,
                SubscriptionPaymentStatuses.Failed,
                PaymentReconciliationOutcome.Failed,
                gatewayStatus.Message ?? "Payment failed.",
                gatewayStatus.TransactionReference,
                cancellationToken),
            _ => new(PaymentReconciliationOutcome.Unavailable,
                gatewayStatus.Message ?? "The gateway did not return a recognised payment status.")
        };
    }

    private async Task<PaymentReconciliationResult> ActivateSubscriptionAsync(
        Guid paymentId,
        string? gatewayMessage,
        string? transactionReference,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var now = DateTime.UtcNow;
        // Serialize confirmation of this payment before reading its state or issuing credits.
        var updated = await _context.SubscriptionPayments
            .Where(x => x.SubscriptionPaymentId == paymentId && x.Status != SubscriptionPaymentStatuses.Paid)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.UpdatedAt, now), cancellationToken);

        if (updated == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return new(PaymentReconciliationOutcome.Paid, "Payment was already confirmed.");
        }

        var payment = await _context.SubscriptionPayments
            .Include(x => x.Package)
            .FirstAsync(x => x.SubscriptionPaymentId == paymentId, cancellationToken);

        payment.PaidAt ??= now;
        if (transactionReference is { Length: > 0 and <= 200 })
            payment.GatewayTransactionReference = transactionReference;

        var unavailableSubscriptions = await _context.UserSubscriptions
            .Where(x => x.UserId == payment.UserId && x.IsActive &&
                        (x.SessionsRemaining <= 0 ||
                         (x.EndDate.HasValue && x.EndDate <= now)))
            .ToListAsync(cancellationToken);

        foreach (var unavailable in unavailableSubscriptions)
        {
            unavailable.IsActive = false;
        }

        var activeSubscription = await _context.UserSubscriptions
            .FirstOrDefaultAsync(x => x.UserId == payment.UserId && x.IsActive &&
                                      x.SessionsRemaining > 0 &&
                                      (!x.EndDate.HasValue || x.EndDate > now), cancellationToken);

        if (activeSubscription is not null)
        {
            payment.Status = SubscriptionPaymentStatuses.PaidRequiresReview;
            payment.StatusMessage = "Payment confirmed while another subscription is active.";
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            _logger.LogError(
                "Paid order {OrderReference} could not be applied because subscription {SubscriptionId} is active",
                payment.OrderReference,
                activeSubscription.SubscriptionId);
            return new(PaymentReconciliationOutcome.RequiresReview,
                "Payment was received, but your existing subscription is still active. Please contact support.");
        }

        var sessions = payment.InvoicedSessions ?? payment.Package.SessionsPerMonth;
        var subscription = new UserSubscription
        {
            UserId = payment.UserId,
            PackageId = payment.PackageId,
            SessionsRemaining = sessions,
            IsTrial = false,
            IsActive = true,
            StartDate = now,
            EndDate = now.AddMonths(1),
            AmountPaid = payment.Amount
        };

        payment.Subscription = subscription;
        payment.Status = SubscriptionPaymentStatuses.Paid;
        payment.StatusMessage = LimitStatusMessage(gatewayMessage ?? "Payment confirmed.");

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new(PaymentReconciliationOutcome.Paid,
            $"Payment confirmed. {sessions} session credits were added to your account.");
    }

    private async Task<PaymentReconciliationResult> UpdateStatusAsync(
        Guid paymentId,
        string status,
        PaymentReconciliationOutcome outcome,
        string message,
        string? transactionReference,
        CancellationToken cancellationToken)
    {
        var unconfirmed = _context.SubscriptionPayments
            .Where(x => x.SubscriptionPaymentId == paymentId &&
                        x.Status != SubscriptionPaymentStatuses.Paid &&
                        x.Status != SubscriptionPaymentStatuses.PaidRequiresReview);
        if (status == SubscriptionPaymentStatuses.Pending)
        {
            // A late pending response must not reopen a closed checkout or compete with a new one.
            unconfirmed = unconfirmed.Where(x => x.Status == SubscriptionPaymentStatuses.Pending);
        }

        var reference = transactionReference is { Length: > 0 and <= 200 } ? transactionReference : null;
        var statusMessage = LimitStatusMessage(message);
        var updated = await unconfirmed.ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.Status, status)
            .SetProperty(x => x.StatusMessage, statusMessage)
            .SetProperty(x => x.GatewayTransactionReference, x => reference ?? x.GatewayTransactionReference)
            .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), cancellationToken);

        if (updated == 0)
        {
            var currentStatus = await _context.SubscriptionPayments
                .Where(x => x.SubscriptionPaymentId == paymentId)
                .Select(x => x.Status)
                .SingleAsync(cancellationToken);
            if (currentStatus == SubscriptionPaymentStatuses.Paid)
                return new(PaymentReconciliationOutcome.Paid, "Payment was already confirmed.");
            if (currentStatus == SubscriptionPaymentStatuses.PaidRequiresReview)
                return new(PaymentReconciliationOutcome.RequiresReview, "Payment was received and the subscription needs review.");
        }

        return new(outcome, statusMessage);
    }

    private static string LimitStatusMessage(string message) =>
        message.Length > 500 ? message[..500] : message;
}

public record PaymentReconciliationResult(PaymentReconciliationOutcome Outcome, string Message);

public enum PaymentReconciliationOutcome
{
    NotFound,
    Pending,
    Paid,
    Failed,
    Cancelled,
    RequiresReview,
    Unavailable
}

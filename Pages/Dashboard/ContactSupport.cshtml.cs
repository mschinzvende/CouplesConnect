using System.ComponentModel.DataAnnotations;
using System.Net;
using CouplesConnect.Models;
using CouplesConnect.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using MimeKit;

namespace CouplesConnect.Pages.Dashboard;

[Authorize]
[RequestSizeLimit(16 * 1024)]
[EnableRateLimiting("dashboard-support")]
public class ContactSupportModel(
    UserManager<ApplicationUser> userManager,
    MessagingService messaging,
    ILogger<ContactSupportModel> logger) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Contact");

    public async Task<IActionResult> OnPostAsync([FromForm] SupportInput input)
    {
        var subject = input.Subject?.Trim();
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(subject) || subject.Any(char.IsControl))
            return BadRequest(new { message = "Enter a subject on one line and a message of up to 4,000 characters." });

        var user = await userManager.GetUserAsync(User);
        if (user is null)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(user.Email) || !MailboxAddress.TryParse(user.Email, out var replyTo))
            return BadRequest(new { message = "Add a valid email address to your account before sending a message." });

        var name = WebUtility.HtmlEncode(user.FullName);
        var email = WebUtility.HtmlEncode(replyTo.Address);
        var message = WebUtility.HtmlEncode(input.Message.Trim()).ReplaceLineEndings("<br>");
        var supportEmail = new EmailMessage
        {
            Subject = $"Dashboard support: {subject}",
            ReplyTo = replyTo.Address,
            HtmlBody = $"<p>From: {name} ({email})</p><p>{message}</p>"
        };

        try
        {
            if (await messaging.SendEmailAsync(ContactAddresses.Support, supportEmail))
                return new JsonResult(new { message = "Your message was sent to support." });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not send a dashboard support message.");
        }

        return new ObjectResult(new { message = $"We couldn't send your message. Try again or email {ContactAddresses.Support}." })
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable
        };
    }

    public class SupportInput
    {
        [Required, StringLength(120)]
        public string Subject { get; set; } = "";

        [Required, StringLength(4000)]
        public string Message { get; set; } = "";
    }
}

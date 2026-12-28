using CouplesConnect.Data;
using CouplesConnect.Models;
using CouplesConnect.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CouplesConnect.Pages;

public class PricingModel(ApplicationDbContext context, IOptions<SmileAndPayOptions> paymentOptions) : PageModel
{
    public IReadOnlyList<Package> Packages { get; private set; } = [];
    public string CurrencyLabel { get; private set; } = string.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Packages = await context.Packages
            .AsNoTracking()
            .Where(package => package.IsActive)
            .OrderBy(package => package.Price)
            .ThenBy(package => package.PackageId)
            .ToListAsync(cancellationToken);

        var configuredCurrency = await context.PlatformSettings
            .AsNoTracking()
            .Select(settings => settings.SmileAndPayCurrencyCode)
            .FirstOrDefaultAsync(cancellationToken);
        var currency = string.IsNullOrWhiteSpace(configuredCurrency)
            ? paymentOptions.Value.CurrencyCode
            : configuredCurrency;
        CurrencyLabel = currency?.Trim() switch
        {
            "840" => "USD",
            "924" => "ZWG",
            { Length: > 0 } code => code,
            _ => string.Empty
        };
    }
}

using CouplesConnect.Data;
using CouplesConnect.Data.Seed;
using CouplesConnect.Hubs;
using CouplesConnect.Models;
using CouplesConnect.Services;
using CouplesConnect.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using System.Security.Claims;


var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5000); // HTTP
    options.ListenAnyIP(5001, listenOptions =>
    {
        listenOptions.UseHttps();
    });
});


//var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
var connectionString = Environment.GetEnvironmentVariable("LV_CH_BTE");

// Add services to the container.
builder.Services.AddRazorPages(options =>
{
    // Keep the conventional URL for existing Smile & Pay transactions and expose
    // a stable gateway-facing route that is independent of the feature folder name.
    options.Conventions.AddPageRoute("/User/Packages/PaymentReturn", "/payments/return");
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("public-contact", httpContext =>
    {
        if (!HttpMethods.IsPost(httpContext.Request.Method))
            return RateLimitPartition.GetNoLimiter("public-contact-read");

        var clientKey = httpContext.Connection.RemoteIpAddress?.MapToIPv4().ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(clientKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 4,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true
        });
    });
    options.AddPolicy("dashboard-support", httpContext =>
    {
        var userId = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!HttpMethods.IsPost(httpContext.Request.Method) || userId is null)
            return RateLimitPartition.GetNoLimiter("dashboard-support-read");

        return RateLimitPartition.GetFixedWindowLimiter(userId, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0
        });
    });
});
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
    options.SignIn.RequireConfirmedEmail = true)
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddDefaultUI();


builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/signin";           // Your custom login page
    options.AccessDeniedPath = "/signin";
});

builder.Services.AddScoped<SubscriptionService>();
builder.Services.AddScoped<SubscriptionPaymentService>();
builder.Services.Configure<SmileAndPayOptions>(
    builder.Configuration.GetSection(SmileAndPayOptions.SectionName));
builder.Services.AddHttpClient<ISmileAndPayClient, SmileAndPayClient>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

builder.Services.AddSignalR();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<AzureCommunicationCallService>();

builder.Services.AddDataProtection();

builder.Services.AddScoped<EncryptionService>();
builder.Services.AddScoped<MessagingService>();
builder.Services.AddScoped<EmailTemplateService>();




builder.Services.AddScoped<SettingsService>();


builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddHostedService<NotificationBackgroundService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    //await ResourceSeeder.SeedAsync(context);
    if (!context.PlatformSettings.Any())
    {
        context.PlatformSettings.Add(new PlatformSetting
        {
            TrialSessions = 2,
            TrialDurationDays = 30,
            CounselorCommissionPercent = 70
        });

        

        context.SaveChanges();
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}



app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapRazorPages();

app.MapHub<SessionHub>("/sessionHub");


using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider
        .GetRequiredService<RoleManager<IdentityRole<Guid>>>();

    string[] roles = { "Admin", "Counselor", "User" };

    foreach (var role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            await roleManager.CreateAsync(new IdentityRole<Guid>
            {
                Id = Guid.NewGuid(),
                Name = role,
                NormalizedName = role.ToUpper()
            });
        }
    }
}

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    await IdentitySeeder.SeedRolesAndAdminAsync(services);
}

app.Run();

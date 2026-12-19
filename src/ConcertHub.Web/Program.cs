using System.Globalization;
using System.Threading.RateLimiting;
using ConcertHub.Web.Cloud;
using ConcertHub.Web.Payments;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddConcertHubKeyVault();
builder.Services.AddControllersWithViews();
builder.Services.AddAntiforgery(o => o.Cookie.Name = "ConcertHub.Antiforgery");
builder.Services.AddSingleton(p => new PaymentSignals(
    p.GetRequiredService<IConfiguration>()["ApplicationInsights:ConnectionString"]));
builder.Services.AddScoped<PaymentSimulator>();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddFixedWindowLimiter("checkout", x =>
    {
        x.PermitLimit = 30;
        x.Window = TimeSpan.FromMinutes(1);
        x.QueueLimit = 0;
        x.AutoReplenishment = true;
    });
});
var app = builder.Build();
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/error");

var language = new CultureInfo("uk-UA");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(language),
    SupportedCultures = [language],
    SupportedUICultures = [language],
    RequestCultureProviders = []
});
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
    ctx.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.MapControllers();
app.Run();

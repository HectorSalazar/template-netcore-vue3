using System.Text.Json;
using Microsoft.Extensions.Options;
using WebTransUrbano.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = ".KioscoWeb.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromDays(366);
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader());
});

builder.Services.Configure<ProxyOptions>(builder.Configuration.GetSection("Backend"));
builder.Services.Configure<FrontendOptions>(builder.Configuration.GetSection("Frontend"));
builder.Services.Configure<LocalMachineOptions>(builder.Configuration.GetSection("LocalMachine"));
builder.Services.Configure<PinPadSecurityOptions>(builder.Configuration.GetSection("PinPadSecurity"));

builder.Services.AddHttpClient("Backend", (sp, c) =>
{
    var opts = sp.GetRequiredService<IOptions<ProxyOptions>>().Value;
    c.BaseAddress = new Uri(opts.BaseUrl);
    c.Timeout = TimeSpan.FromSeconds(100);
});

builder.Services.AddHttpClient("LocalMachine", (sp, c) =>
{
    var opts = sp.GetRequiredService<IOptions<LocalMachineOptions>>().Value;
    c.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds > 0 ? opts.TimeoutSeconds : 3);
});

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        var path = context.File.PhysicalPath ?? string.Empty;

        if (path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            context.Context.Response.Headers["Pragma"] = "no-cache";
            context.Context.Response.Headers["Expires"] = "0";
        }
    },
});

app.UseCors("AllowAll");
app.UseSession();
app.UseAuthorization();

app.MapGet("/app-config.js", (HttpContext httpContext, IOptions<FrontendOptions> options) =>
{
    var frontend = options.Value;

    var basePath = string.IsNullOrWhiteSpace(frontend.BasePath)
        ? "/"
        : frontend.BasePath.Trim();

    if (!basePath.StartsWith("/"))
        basePath = "/" + basePath;

    if (!basePath.EndsWith("/"))
        basePath += "/";

    var payload = new
    {
        basePath,
        apiBaseUrl = frontend.ApiBaseUrl,
        pinPadUrl = frontend.PinPadUrl,
        rucEmpresaBranding = frontend.RucEmpresaBranding,
    };

    var json = JsonSerializer.Serialize(payload);
    httpContext.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
    httpContext.Response.Headers["Pragma"] = "no-cache";
    httpContext.Response.Headers["Expires"] = "0";

    return Results.Text($"window.__APP_CONFIG__ = {json};", "application/javascript");
});

// Compatibilidad con rutas antiguas que algunos navegadores pueden conservar en caché.
app.MapGet("/kiosk/result/access", () => Results.Redirect("/kiosk/result/success", permanent: false));
app.MapGet("/kiosk/success/access", () => Results.Redirect("/kiosk/result/success", permanent: false));

app.MapControllers();
app.MapFallbackToFile("index.html");
app.Run();

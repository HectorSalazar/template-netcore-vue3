using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WebTransUrbano.Models;

namespace WebTransUrbano.Controllers;

[ApiController]
[Route("CarritoComprasApi/{**path}")]
public class ApiProxyController : ControllerBase
{
    private const string SessionTokenKey = "BackendBearerToken";
    private const string GenerateTokenRelativePath = "api/Autentication/GenerateJSONWebToken";

    private static readonly HashSet<string> HopByHopHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection","Keep-Alive","Proxy-Authenticate","Proxy-Authorization",
        "TE","Trailer","Transfer-Encoding","Upgrade","Host"
    };

    private readonly IHttpClientFactory _factory;
    private readonly ProxyOptions _opts;
    private readonly ILogger<ApiProxyController> _logger;

    public ApiProxyController(IHttpClientFactory factory, IOptions<ProxyOptions> options, ILogger<ApiProxyController> logger)
    {
        _factory = factory;
        _opts = options.Value;
        _logger = logger;
    }

    [HttpGet, HttpPost, HttpPut, HttpDelete, HttpPatch]
    public async Task<IActionResult> Forward(string path)
    {
        if (IsGenerateTokenRequest(path))
            return await ForwardGenerateToken(path);

        var client = _factory.CreateClient("Backend");
        var targetUri = BuildTargetUri(path);

        using var target = new HttpRequestMessage(new HttpMethod(Request.Method), targetUri);

        CopyBody(target);
        CopyHeaders(target);
        ApplyAuthorizationHeader(target);

        using var response = await client.SendAsync(target, HttpCompletionOption.ResponseHeadersRead, HttpContext.RequestAborted);

        await CopyResponse(response);
        return new EmptyResult();
    }

    private async Task<IActionResult> ForwardGenerateToken(string path)
    {
        var client = _factory.CreateClient("Backend");
        var targetUri = BuildTargetUri(path);

        using var target = new HttpRequestMessage(HttpMethod.Get, targetUri);
        CopyHeaders(target, includeAuthorization: false);

        using var response = await client.SendAsync(target, HttpCompletionOption.ResponseContentRead, HttpContext.RequestAborted);
        var rawBody = await response.Content.ReadAsStringAsync(HttpContext.RequestAborted);

        if (response.IsSuccessStatusCode)
        {
            var token = ExtractToken(rawBody);

            if (!string.IsNullOrWhiteSpace(token))
            {
                HttpContext.Session.SetString(SessionTokenKey, token);
                _logger.LogInformation("JWT actualizado en sesión para {Path}", path);
            }
            else
            {
                _logger.LogWarning("GenerateJSONWebToken respondió sin token utilizable. Body: {Body}", rawBody);
            }
        }

        CopyResponseHeaders(response);
        Response.StatusCode = (int)response.StatusCode;
        Response.ContentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";

        await Response.WriteAsync(rawBody);
        return new EmptyResult();
    }

    private Uri BuildTargetUri(string path)
    {
        var normalizedBaseUrl = _opts.BaseUrl.TrimEnd('/');
        var query = Request.QueryString.HasValue ? Request.QueryString.Value : string.Empty;
        return new Uri($"{normalizedBaseUrl}/{path}{query}");
    }

    private void CopyBody(HttpRequestMessage target)
    {
        if (Request.ContentLength > 0 || Request.Body.CanRead)
        {
            target.Content = new StreamContent(Request.Body);

            if (!string.IsNullOrEmpty(Request.ContentType))
                target.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(Request.ContentType);
        }
    }

    private void CopyHeaders(HttpRequestMessage target, bool includeAuthorization = true)
    {
        foreach (var header in Request.Headers)
        {
            if (HopByHopHeaders.Contains(header.Key))
                continue;

            if (!includeAuthorization && header.Key.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!target.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
                target.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }
    }

    private void ApplyAuthorizationHeader(HttpRequestMessage target)
    {
        if (!_opts.ForwardIncomingAuthorization)
            target.Headers.Authorization = null;

        if (_opts.ForwardIncomingAuthorization && target.Headers.Authorization is not null)
            return;

        var sessionToken = HttpContext.Session.GetString(SessionTokenKey);
        var tokenToSend = !string.IsNullOrWhiteSpace(sessionToken)
            ? sessionToken
            : _opts.StaticBearerToken;

        if (string.IsNullOrWhiteSpace(tokenToSend))
        {
            _logger.LogWarning("No hay JWT en sesión para reenviar {Method} {Path}", Request.Method, Request.Path);
            return;
        }

        target.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenToSend);
    }

    private async Task CopyResponse(HttpResponseMessage response)
    {
        CopyResponseHeaders(response);
        Response.StatusCode = (int)response.StatusCode;
        await response.Content.CopyToAsync(Response.Body);
    }

    private void CopyResponseHeaders(HttpResponseMessage response)
    {
        foreach (var header in response.Headers)
            Response.Headers[header.Key] = header.Value.ToArray();

        foreach (var header in response.Content.Headers)
            Response.Headers[header.Key] = header.Value.ToArray();

        Response.Headers.Remove("transfer-encoding");
    }

    private static bool IsGenerateTokenRequest(string? path)
        => string.Equals(path?.Trim('/'), GenerateTokenRelativePath, StringComparison.OrdinalIgnoreCase);

    private static string? ExtractToken(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return null;

        var trimmed = rawBody.Trim();

        try
        {
            if (trimmed.StartsWith("\"", StringComparison.Ordinal))
                return JsonSerializer.Deserialize<string>(trimmed)?.Trim();

            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(trimmed);
                var root = document.RootElement;

                foreach (var propertyName in new[] { "token", "accessToken", "jwt", "value", "Value" })
                {
                    if (root.TryGetProperty(propertyName, out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String)
                        return tokenElement.GetString()?.Trim();
                }
            }
        }
        catch
        {
        }

        return trimmed.Trim('"');
    }
}

using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WebTransUrbano.Models;

namespace WebTransUrbano.Controllers;

[ApiController]
[Route("api/local-machine")]
public class LocalMachineController : ControllerBase
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly LocalMachineOptions _options;
    private readonly ILogger<LocalMachineController> _logger;

    public LocalMachineController(
        IHttpClientFactory httpClientFactory,
        IOptions<LocalMachineOptions> options,
        ILogger<LocalMachineController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger;
    }

    [HttpGet("terminal")]
    public async Task<IActionResult> GetTerminal(CancellationToken cancellationToken)
    {
        var fallbackTerminal = _options.FallbackTerminal > 0 ? _options.FallbackTerminal : 174;

        try
        {
            var client = _httpClientFactory.CreateClient("LocalMachine");
            using var response = await client.GetAsync(_options.TerminalInfoUrl, cancellationToken);
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("No se pudo leer la terminal local desde {Url}. Status={StatusCode}", _options.TerminalInfoUrl, (int)response.StatusCode);
                return Ok(new
                {
                    terminal = fallbackTerminal,
                    fallback = true,
                    found = false,
                    message = $"El servicio local respondió {(int)response.StatusCode}. Se usará la terminal por defecto.",
                });
            }

            var terminal = TryExtractTerminal(raw, fallbackTerminal, out var found);

            return Ok(new
            {
                terminal,
                fallback = !found,
                found,
                message = found
                    ? "Terminal obtenida correctamente desde el servicio local."
                    : "No se encontró el campo terminal en el servicio local. Se usará la terminal por defecto.",
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo consultar el servicio local de terminal en {Url}", _options.TerminalInfoUrl);

            return Ok(new
            {
                terminal = fallbackTerminal,
                fallback = true,
                found = false,
                message = "No se pudo consultar el servicio local. Se usará la terminal por defecto.",
            });
        }
    }

    private static int TryExtractTerminal(string? raw, int fallbackTerminal, out bool found)
    {
        found = false;

        if (string.IsNullOrWhiteSpace(raw))
            return fallbackTerminal;

        try
        {
            using var document = JsonDocument.Parse(raw);

            if (TryExtractTerminalFromElement(document.RootElement, out var terminal) && terminal > 0)
            {
                found = true;
                return terminal;
            }
        }
        catch
        {
        }

        return fallbackTerminal;
    }

    private static bool TryExtractTerminalFromElement(JsonElement element, out int terminal)
    {
        terminal = 0;

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                if (TryReadTerminalProperty(element, out terminal))
                    return true;

                foreach (var property in element.EnumerateObject())
                {
                    if (TryExtractTerminalFromElement(property.Value, out terminal))
                        return true;
                }

                return false;
            }
            case JsonValueKind.Array:
            {
                foreach (var item in element.EnumerateArray())
                {
                    if (TryExtractTerminalFromElement(item, out terminal))
                        return true;
                }

                return false;
            }
            case JsonValueKind.String:
            {
                return int.TryParse(element.GetString(), out terminal) && terminal > 0;
            }
            case JsonValueKind.Number:
            {
                return element.TryGetInt32(out terminal) && terminal > 0;
            }
            default:
                return false;
        }
    }

    private static bool TryReadTerminalProperty(JsonElement element, out int terminal)
    {
        terminal = 0;

        foreach (var propertyName in new[] { "terminal", "Terminal", "userTerminal", "UserTerminal" })
        {
            if (!element.TryGetProperty(propertyName, out var terminalElement))
                continue;

            if (TryExtractTerminalFromElement(terminalElement, out terminal))
                return true;
        }

        return false;
    }
}

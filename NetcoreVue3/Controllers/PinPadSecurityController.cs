using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WebTransUrbano.Models;

namespace WebTransUrbano.Controllers;

[ApiController]
[Route("api/pinpad-security")]
public class PinPadSecurityController : ControllerBase
{
    private readonly PinPadSecurityOptions _options;

    public PinPadSecurityController(IOptions<PinPadSecurityOptions> options)
    {
        _options = options.Value;
    }

    [HttpPost("validate")]
    public IActionResult Validate([FromBody] ValidateProtectedActionPasswordRequest? request)
    {
        var configuredPassword = _options.ProtectedActionsPassword?.Trim() ?? string.Empty;
        var providedPassword = request?.Password?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(configuredPassword))
        {
            return Ok(new
            {
                valid = true,
                message = "No hay clave configurada para las acciones protegidas.",
            });
        }

        var isValid = string.Equals(configuredPassword, providedPassword, StringComparison.Ordinal);

        return Ok(new
        {
            valid = isValid,
            message = isValid
                ? "Clave válida."
                : "Clave incorrecta.",
        });
    }

    public class ValidateProtectedActionPasswordRequest
    {
        public string? Password { get; set; }
    }
}

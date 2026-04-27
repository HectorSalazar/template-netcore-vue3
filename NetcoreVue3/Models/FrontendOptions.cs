namespace WebTransUrbano.Models;

public class FrontendOptions
{
    public string BasePath { get; set; } = "/";
    public string ApiBaseUrl { get; set; } = "/CarritoComprasApi/api";
    public string PinPadUrl { get; set; } = "http://localhost:9086";
    public string RucEmpresaBranding { get; set; } = "";
}

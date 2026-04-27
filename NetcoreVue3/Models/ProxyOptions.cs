namespace WebTransUrbano.Models
{
    public class ProxyOptions
    {
        public string BaseUrl { get; set; } = "";
        public bool ForwardIncomingAuthorization { get; set; } = true;
        public string? StaticBearerToken { get; set; }
    }
}

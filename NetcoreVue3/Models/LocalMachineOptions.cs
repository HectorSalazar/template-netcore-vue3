namespace WebTransUrbano.Models;

public class LocalMachineOptions
{
    public string TerminalInfoUrl { get; set; } = "http://localhost:9100/";
    public int TimeoutSeconds { get; set; } = 3;
    public int FallbackTerminal { get; set; } = 174;
}

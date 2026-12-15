namespace SaraCdn.Configuration;

public class ImageTokenOptions
{
    public bool EnforceToken { get; set; } = true;
    public string Issuer { get; set; } = "sara-cdn";
    public string Audience { get; set; } = "sara-app";
    public int LifetimeMinutes { get; set; } = 15;
    public List<string> SigningKeys { get; set; } = [];
    public List<string> AppKeys { get; set; } = [];
}

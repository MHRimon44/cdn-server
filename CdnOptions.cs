namespace SaraCdn;

public class CdnOptions
{
    public string OriginBaseUrl { get; set; } = "";
    public ImageTokenOptions ImageToken { get; set; } = new();
    public WebpConversionOptions WebpConversion { get; set; } = new();
}

public class WebpConversionOptions
{
    public bool Enabled { get; set; } = true;
    public int Quality { get; set; } = 80;
    public int MaxSourceMegabytes { get; set; } = 20;
    public int MaxMegapixels { get; set; } = 40;
}

public class ImageTokenOptions
{
    public bool EnforceToken { get; set; } = true;
    public string Issuer { get; set; } = "sara-cdn";
    public string Audience { get; set; } = "sara-app";
    public int LifetimeMinutes { get; set; } = 15;
    public List<string> SigningKeys { get; set; } = [];
    public List<string> AppKeys { get; set; } = [];
}

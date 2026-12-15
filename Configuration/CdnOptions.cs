namespace SaraCdn.Configuration;

public class CdnOptions
{
    public const string SectionName = "Cdn";

    public string OriginBaseUrl { get; set; } = "";
    public ImageTokenOptions ImageToken { get; set; } = new();
    public WebpConversionOptions WebpConversion { get; set; } = new();
}

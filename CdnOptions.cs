namespace SaraCdn;

public class CdnOptions
{
    /// Backend that all requests are forwarded to. Set per environment in appsettings.{Environment}.json.
    public string OriginBaseUrl { get; set; } = "";
}

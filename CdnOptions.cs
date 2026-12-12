namespace SaraCdn;

public class CdnOptions
{
    /// Backend that all requests are forwarded to. Set per environment in appsettings.{Environment}.json.
    public string OriginBaseUrl { get; set; } = "";

    public ImageTokenOptions ImageToken { get; set; } = new();
}

public class ImageTokenOptions
{
    /// true (default) = requests without a valid token get 401 and never reach the backend.
    /// false = emergency switch only: log them and forward anyway.
    public bool EnforceToken { get; set; } = true;

    public string Issuer { get; set; } = "sara-cdn";
    public string Audience { get; set; } = "sara-app";
    public int LifetimeMinutes { get; set; } = 15;

    /// Keys used to sign tokens (at least 32 characters each). The first one signs new tokens;
    /// all of them are accepted, so a key can be rotated without logging anyone out.
    /// Set as SIGNING_KEY in .env.development / .env.staging / .env.production.
    public List<string> SigningKeys { get; set; } = [];

    /// Keys the app must send in X-App-Key to get a token. Several allowed for rotation.
    /// Set as APP_KEY in .env.development / .env.staging / .env.production.
    public List<string> AppKeys { get; set; } = [];
}

namespace SaraCdn.ImageTokens;

/// Headers the app sends to this server. Same names as in the app's src/lib/imageToken.ts.
public static class CdnHeaderNames
{
    public const string AppKey = "X-App-Key";
    public const string ImageToken = "X-Image-Token";
}

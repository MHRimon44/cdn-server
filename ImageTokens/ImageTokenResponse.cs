namespace SaraCdn.ImageTokens;

public record ImageTokenResponse(string Token, DateTimeOffset ExpiresAt);

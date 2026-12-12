using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SaraCdn;

public record ImageTokenResponse(string Token, DateTimeOffset ExpiresAt);

public enum ImageTokenCheckResult { Valid, Missing, Invalid }

/// Creates and checks the short-lived JWT the app sends in the X-Image-Token header.
public class ImageTokenService
{
    public const string ImageTokenHeaderName = "X-Image-Token";
    public const string AppKeyHeaderName = "X-App-Key";

    private readonly ImageTokenOptions imageTokenOptions;
    private readonly JsonWebTokenHandler jsonWebTokenHandler = new();
    private readonly SigningCredentials signingCredentials;
    private readonly TokenValidationParameters tokenValidationParameters;
    private readonly byte[][] appKeyBytesList;

    public ImageTokenService(IOptions<CdnOptions> cdnOptions)
    {
        imageTokenOptions = cdnOptions.Value.ImageToken;

        var signingKeys = imageTokenOptions.SigningKeys
            .Select(signingKey => new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)))
            .ToList();

        signingCredentials = new SigningCredentials(signingKeys[0], SecurityAlgorithms.HmacSha256);

        tokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = imageTokenOptions.Issuer,
            ValidAudience = imageTokenOptions.Audience,
            IssuerSigningKeys = signingKeys,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        };

        appKeyBytesList = imageTokenOptions.AppKeys.Select(Encoding.UTF8.GetBytes).ToArray();
    }

    public bool EnforceToken => imageTokenOptions.EnforceToken;

    public bool IsValidAppKey(string? givenAppKey)
    {
        if (string.IsNullOrEmpty(givenAppKey)) return false;
        var givenAppKeyBytes = Encoding.UTF8.GetBytes(givenAppKey);
        return appKeyBytesList.Any(appKeyBytes => CryptographicOperations.FixedTimeEquals(givenAppKeyBytes, appKeyBytes));
    }

    public ImageTokenResponse CreateToken()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(imageTokenOptions.LifetimeMinutes);

        var token = jsonWebTokenHandler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = imageTokenOptions.Issuer,
            Audience = imageTokenOptions.Audience,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = signingCredentials,
        });

        return new ImageTokenResponse(token, expiresAt);
    }

    public async Task<ImageTokenCheckResult> CheckTokenAsync(string? imageToken)
    {
        if (string.IsNullOrWhiteSpace(imageToken)) return ImageTokenCheckResult.Missing;

        var validationResult = await jsonWebTokenHandler.ValidateTokenAsync(imageToken, tokenValidationParameters);
        return validationResult.IsValid ? ImageTokenCheckResult.Valid : ImageTokenCheckResult.Invalid;
    }
}

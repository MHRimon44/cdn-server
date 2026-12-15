using System.Text;
using Microsoft.Extensions.Options;
using NetVips;
using SaraCdn.Configuration;

namespace SaraCdn.WebpConversion;

public class WebpImageConverter
{
    public const string WebpContentType = "image/webp";

    private static readonly HashSet<string> ConvertibleContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/pjpeg", "image/png", "image/tiff", "image/avif",
    };

    private static readonly byte[] AnimatedPngChunkName = Encoding.ASCII.GetBytes("acTL");
    private static readonly byte[] PngImageDataChunkName = Encoding.ASCII.GetBytes("IDAT");

    private readonly WebpConversionOptions webpConversionOptions;

    private readonly SemaphoreSlim conversionSlots = new(Environment.ProcessorCount);

    static WebpImageConverter()
    {
        Cache.Max = 0;
    }

    public WebpImageConverter(IOptions<CdnOptions> cdnOptions)
    {
        webpConversionOptions = cdnOptions.Value.WebpConversion;
    }

    public bool Enabled => webpConversionOptions.Enabled;

    public long MaxSourceBytes => webpConversionOptions.MaxSourceMegabytes * 1024L * 1024L;

    public static string? GetMediaType(string? contentType) => contentType?.Split(';')[0].Trim().ToLowerInvariant();

    public static bool IsConvertible(string? contentType) =>
        GetMediaType(contentType) is { } mediaType && ConvertibleContentTypes.Contains(mediaType);

    public async Task<WebpConversionResult> ConvertAsync(byte[] sourceBytes, CancellationToken cancellationToken)
    {
        if (IsAnimatedPng(sourceBytes))
            return new WebpConversionResult(null, "animated png, kept original");

        await conversionSlots.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Convert(sourceBytes), cancellationToken);
        }
        finally
        {
            conversionSlots.Release();
        }
    }

    private WebpConversionResult Convert(byte[] sourceBytes)
    {
        using var sourceImage = Image.NewFromBuffer(sourceBytes);

        var frameCount = sourceImage.Contains("n-pages") ? (int)sourceImage.Get("n-pages") : 1;
        if (frameCount > 1)
            return new WebpConversionResult(null, $"{frameCount} frames, kept original");

        var sourceMegapixels = (double)sourceImage.Width * sourceImage.Height / 1_000_000;
        if (sourceMegapixels > webpConversionOptions.MaxMegapixels)
            return new WebpConversionResult(null, $"{sourceMegapixels:0} megapixels is over the limit, sent original");

        var webpBytes = sourceImage.WebpsaveBuffer(q: webpConversionOptions.Quality, keep: Enums.ForeignKeep.Icc);
        return new WebpConversionResult(webpBytes, "converted");
    }

    private static bool IsAnimatedPng(byte[] sourceBytes)
    {
        var sourceSpan = sourceBytes.AsSpan();
        var imageDataPosition = sourceSpan.IndexOf(PngImageDataChunkName);
        var headerPart = imageDataPosition >= 0 ? sourceSpan[..imageDataPosition] : sourceSpan;
        return headerPart.IndexOf(AnimatedPngChunkName) >= 0;
    }
}

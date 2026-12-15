namespace SaraCdn.Configuration;

public class WebpConversionOptions
{
    public bool Enabled { get; set; } = true;
    public int Quality { get; set; } = 80;
    public int MaxSourceMegabytes { get; set; } = 20;
    public int MaxMegapixels { get; set; } = 40;
}

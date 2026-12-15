namespace SaraCdn.Configuration;

/// Reads the single .env file. Lines starting with # are ignored, so only the uncommented block counts.
/// Stops the server with a clear message when the file is missing, a value is empty, or two blocks are uncommented.
public static class EnvFileReader
{
    public const string EnvFileName = ".env";

    private static readonly string[] RequiredKeys = ["ENVIRONMENT", "ORIGIN_BASE_URL", "APP_KEY", "SIGNING_KEY"];

    public static Dictionary<string, string> Read()
    {
        var envFilePath = FindEnvFile()
            ?? throw new InvalidOperationException(
                $"{EnvFileName} not found. Put it next to SaraCdn.dll (or in the project folder when running locally).");

        var envFileValues = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(envFilePath))
        {
            var trimmedLine = line.Trim();
            if (trimmedLine.Length == 0 || trimmedLine.StartsWith('#') || !trimmedLine.Contains('=')) continue;

            var lineParts = trimmedLine.Split('=', 2);
            var settingName = lineParts[0].Trim();
            var settingValue = lineParts[1].Trim();

            if (envFileValues.ContainsKey(settingName))
                throw new InvalidOperationException(
                    $"{settingName} is set twice in {envFilePath}. Keep only ONE block uncommented.");

            envFileValues[settingName] = settingValue;
        }

        var missingKeys = RequiredKeys.Where(requiredKey => string.IsNullOrWhiteSpace(envFileValues.GetValueOrDefault(requiredKey))).ToList();
        if (missingKeys.Count > 0)
            throw new InvalidOperationException(
                $"Missing in {envFilePath}: {string.Join(", ", missingKeys)}. Is one block uncommented?");

        return envFileValues;
    }

    /// Current folder first (project folder for `dotnet run`, site folder on IIS), then the folder of SaraCdn.dll.
    private static string? FindEnvFile() =>
        new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }
            .Select(folder => Path.Combine(folder, EnvFileName))
            .FirstOrDefault(File.Exists);
}

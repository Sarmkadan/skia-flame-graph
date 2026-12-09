namespace SkiaFlameGraph.Core.Parsing;

/// <summary>
/// Constants used by <see cref="ProfileLoader"/>.
/// </summary>
internal static class ProfileLoaderConstants
{
    /// <summary>The only file extension accepted for speedscope profiles (compared case-insensitively).</summary>
    public const string SupportedExtension = ".json";

    /// <summary>The format name logged for files accepted by <see cref="ProfileLoader"/>.</summary>
    public const string DetectedFormat = "speedscope";
}

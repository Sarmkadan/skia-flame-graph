using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace SkiaFlameGraph.Core.Parsing;

/// <summary>
/// Validates a profile file on disk before it is opened: the path must be non-empty, the file must exist,
/// it must have a supported extension, and it must not exceed <see cref="ParseLimits.MaxFileBytes"/>.
/// Accepted files are logged at Information; malformed input reported by the parser is logged at Warning.
/// </summary>
public static partial class ProfileLoader
{
    /// <summary>
    /// Checks that <paramref name="path"/> names a profile file that can be loaded.
    /// </summary>
    /// <param name="path">The path to the profile file.</param>
    /// <param name="limits">Limits to enforce (for <see cref="ParseLimits.MaxFileBytes"/>), or <c>null</c> to use <see cref="ParseLimits.Default"/>.</param>
    /// <param name="logger">Logger that receives the accepted file's path, size and format, or <c>null</c> to log nothing.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty or whitespace.</exception>
    /// <exception cref="FileNotFoundException">Thrown when no file exists at <paramref name="path"/>.</exception>
    /// <exception cref="NotSupportedException">Thrown when the file extension is not <c>.json</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a limit in <paramref name="limits"/> is zero or negative.</exception>
    /// <exception cref="ParseLimitExceededException">Thrown when the file is larger than <see cref="ParseLimits.MaxFileBytes"/>.</exception>
    public static void Validate(string path, ParseLimits? limits = null, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Profile path must not be empty or whitespace.", nameof(path));

        var effective = limits ?? ParseLimits.Default;
        effective.Validate();

        if (!File.Exists(path))
            throw new FileNotFoundException($"Profile file not found: '{path}'.", path);

        var extension = Path.GetExtension(path);
        if (!string.Equals(extension, ProfileLoaderConstants.SupportedExtension, StringComparison.OrdinalIgnoreCase))
        {
            var shown = extension.Length == 0 ? "(none)" : extension;
            throw new NotSupportedException(
                $"Unsupported profile file extension '{shown}' for '{path}'; expected '{ProfileLoaderConstants.SupportedExtension}'.");
        }

        var length = new FileInfo(path).Length;
        if (length > effective.MaxFileBytes)
            throw new ParseLimitExceededException(nameof(ParseLimits.MaxFileBytes), effective.MaxFileBytes, length);

        LogFileAccepted(logger ?? NullLogger.Instance, path, length, ProfileLoaderConstants.DetectedFormat);
    }

    /// <summary>Logs that a profile file passed validation.</summary>
    [LoggerMessage(EventId = 1000, Level = LogLevel.Information,
        Message = "Profile file accepted: path={Path}, size={SizeBytes} bytes, format={Format}")]
    internal static partial void LogFileAccepted(ILogger logger, string path, long sizeBytes, string format);

    /// <summary>Logs the outcome of a successful parse: duration, detected profile type and frame count.</summary>
    [LoggerMessage(EventId = 1001, Level = LogLevel.Information,
        Message = "Profile parsed: path={Path}, profileType={ProfileType}, frames={FrameCount}, durationMs={DurationMs}")]
    internal static partial void LogParseCompleted(ILogger logger, string path, string profileType, int frameCount, double durationMs);

    /// <summary>Logs malformed input that was skipped or rejected while parsing.</summary>
    [LoggerMessage(EventId = 1002, Level = LogLevel.Warning,
        Message = "Malformed profile data: path={Path}, detail={Detail}")]
    internal static partial void LogMalformedData(ILogger logger, string path, string detail);
}

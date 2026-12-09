using System.Text.Json;
using Microsoft.Extensions.Logging;
using SkiaFlameGraph.Core.Parsing;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Tests that <see cref="ProfileLoader"/> and <see cref="SpeedscopeParser.ParseFile(string, out SpeedscopeParser.ParseDiagnostics, CancellationToken, Action{string}?, ParseLimits?, ILogger?)"/>
/// emit the expected log entries at the expected levels.
/// </summary>
public class ProfileLoaderLoggingTests : IDisposable
{
    private const string MinimalJson = """{"shared":{"frames":[{"name":"a"}]},"profiles":[{"type":"sampled","unit":"none","startValue":0,"endValue":1,"samples":[[0]],"weights":[1]}]}""";
    private const string UnbalancedJson = """{"shared":{"frames":[{"name":"a"}]},"profiles":[{"type":"evented","unit":"none","startValue":0,"endValue":2,"events":[{"type":"C","at":0,"frame":0}]}]}""";

    private readonly string _tempDir;

    /// <summary>
    /// Creates an isolated temporary directory for the test files.
    /// </summary>
    public ProfileLoaderLoggingTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "skia-flame-profile-logging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    /// <summary>
    /// Removes the temporary directory created for the test.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    /// <summary>
    /// Verifies that an accepted file is logged at Information with its path, size and detected format.
    /// </summary>
    [Fact]
    public void Validate_AcceptedFile_LogsPathSizeAndFormatAtInformation()
    {
        var path = WriteFile("ok.speedscope.json", MinimalJson);
        var logger = new CapturingLogger();

        ProfileLoader.Validate(path, logger: logger);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(path, entry.Message);
        Assert.Contains("format=speedscope", entry.Message);
        Assert.Contains($"size={new FileInfo(path).Length} bytes", entry.Message);
    }

    /// <summary>
    /// Verifies that a successful parse logs the profile type, frame count and duration at Information.
    /// </summary>
    [Fact]
    public void ParseFile_ValidFile_LogsProfileTypeFrameCountAndDurationAtInformation()
    {
        var path = WriteFile("ok.speedscope.json", MinimalJson);
        var logger = new CapturingLogger();

        SpeedscopeParser.ParseFile(path, out _, logger: logger);

        var parsed = Assert.Single(logger.Entries, e => e.Message.StartsWith("Profile parsed", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, parsed.Level);
        Assert.Contains("profileType=sampled", parsed.Message);
        Assert.Contains("frames=1", parsed.Message);
        Assert.Contains("durationMs=", parsed.Message);
    }

    /// <summary>
    /// Verifies that a parser warning about an unbalanced close event is logged at Warning.
    /// </summary>
    [Fact]
    public void ParseFile_UnbalancedCloseEvent_LogsMalformedDataAtWarning()
    {
        var path = WriteFile("unbalanced.speedscope.json", UnbalancedJson);
        var logger = new CapturingLogger();

        SpeedscopeParser.ParseFile(path, out var diagnostics, logger: logger);

        Assert.Equal(1, diagnostics.UnbalancedCloseEventsSkipped);
        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("unbalanced close event", warning.Message);
    }

    /// <summary>
    /// Verifies that a document that is not valid JSON is logged at Warning before the exception propagates.
    /// </summary>
    [Fact]
    public void ParseFile_InvalidJson_LogsMalformedDataAtWarningAndRethrows()
    {
        var path = WriteFile("broken.speedscope.json", "{ not json");
        var logger = new CapturingLogger();

        Assert.Throws<JsonException>(() => SpeedscopeParser.ParseFile(path, out _, logger: logger));

        var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(path, warning.Message);
    }

    /// <summary>
    /// Verifies that omitting the logger still parses successfully (the NullLogger default path).
    /// </summary>
    [Fact]
    public void ParseFile_NoLogger_StillParses()
    {
        var path = WriteFile("ok.speedscope.json", MinimalJson);

        var root = SpeedscopeParser.ParseFile(path);

        Assert.NotNull(root);
    }

    private string WriteFile(string name, string content)
    {
        var path = Path.Combine(_tempDir, name);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>
    /// Captures every log entry written to it so tests can assert on level and message.
    /// </summary>
    private sealed class CapturingLogger : ILogger
    {
        /// <summary>Gets the entries written so far.</summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = new();

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}

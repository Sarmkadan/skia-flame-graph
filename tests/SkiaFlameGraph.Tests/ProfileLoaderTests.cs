using System.Text;
using SkiaFlameGraph.Core.Parsing;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Tests for the input guards in <see cref="ProfileLoader"/> and their wiring into <see cref="SpeedscopeParser.ParseFile(string, CancellationToken, ParseLimits?)"/>.
/// </summary>
public class ProfileLoaderTests : IDisposable
{
    private const string MinimalJson = """{"shared":{"frames":[{"name":"a"}]},"profiles":[{"type":"sampled","unit":"none","startValue":0,"endValue":1,"samples":[[0]],"weights":[1]}]}""";

    private readonly string _tempDir;

    /// <summary>
    /// Creates an isolated temporary directory for the test files.
    /// </summary>
    public ProfileLoaderTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "skia-flame-profile-loader-" + Guid.NewGuid().ToString("N"));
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
    /// Verifies that a null path is rejected with <see cref="ArgumentNullException"/>.
    /// </summary>
    [Fact]
    public void Validate_NullPath_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => ProfileLoader.Validate(null!));
    }

    /// <summary>
    /// Verifies that an empty path is rejected with <see cref="ArgumentException"/> naming the parameter.
    /// </summary>
    [Fact]
    public void Validate_EmptyPath_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ProfileLoader.Validate(string.Empty));

        Assert.Equal("path", ex.ParamName);
    }

    /// <summary>
    /// Verifies that a whitespace-only path is rejected with <see cref="ArgumentException"/>.
    /// </summary>
    [Fact]
    public void Validate_WhitespacePath_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => ProfileLoader.Validate("   "));

        Assert.Equal("path", ex.ParamName);
    }

    /// <summary>
    /// Verifies that a path with no file behind it raises <see cref="FileNotFoundException"/> carrying the path.
    /// </summary>
    [Fact]
    public void Validate_NonExistentFile_ThrowsFileNotFoundWithPath()
    {
        var path = Path.Combine(_tempDir, "missing.speedscope.json");

        var ex = Assert.Throws<FileNotFoundException>(() => ProfileLoader.Validate(path));

        Assert.Equal(path, ex.FileName);
        Assert.Contains(path, ex.Message);
    }

    /// <summary>
    /// Verifies that a directory is not accepted as a profile and reports it as not found.
    /// </summary>
    [Fact]
    public void Validate_DirectoryPath_ThrowsFileNotFound()
    {
        var dirPath = Path.Combine(_tempDir, "folder.json");
        Directory.CreateDirectory(dirPath);

        Assert.Throws<FileNotFoundException>(() => ProfileLoader.Validate(dirPath));
    }

    /// <summary>
    /// Verifies that an existing file with a non-JSON extension raises <see cref="NotSupportedException"/> naming the extension.
    /// </summary>
    [Fact]
    public void Validate_UnsupportedExtension_ThrowsNotSupportedWithExtension()
    {
        var path = WriteFile("stacks.txt", MinimalJson);

        var ex = Assert.Throws<NotSupportedException>(() => ProfileLoader.Validate(path));

        Assert.Contains(".txt", ex.Message);
        Assert.Contains(".json", ex.Message);
    }

    /// <summary>
    /// Verifies that a file with no extension is rejected with <see cref="NotSupportedException"/>.
    /// </summary>
    [Fact]
    public void Validate_NoExtension_ThrowsNotSupported()
    {
        var path = WriteFile("profile", MinimalJson);

        var ex = Assert.Throws<NotSupportedException>(() => ProfileLoader.Validate(path));

        Assert.Contains("(none)", ex.Message);
    }

    /// <summary>
    /// Verifies that the <c>.json</c> extension is matched case-insensitively.
    /// </summary>
    [Fact]
    public void Validate_UppercaseJsonExtension_Passes()
    {
        var path = WriteFile("PROFILE.JSON", MinimalJson);

        ProfileLoader.Validate(path);
    }

    /// <summary>
    /// Verifies that a file larger than the configured <see cref="ParseLimits.MaxFileBytes"/> is rejected.
    /// </summary>
    [Fact]
    public void Validate_FileAboveConfiguredLimit_ThrowsParseLimitExceeded()
    {
        var path = WriteFile("big.json", MinimalJson);
        var size = new FileInfo(path).Length;
        var limits = new ParseLimits { MaxFileBytes = size - 1 };

        var ex = Assert.Throws<ParseLimitExceededException>(() => ProfileLoader.Validate(path, limits));

        Assert.Equal(nameof(ParseLimits.MaxFileBytes), ex.LimitName);
        Assert.Equal(size - 1, ex.Limit);
        Assert.Equal(size, ex.Actual);
    }

    /// <summary>
    /// Verifies that a file whose size equals <see cref="ParseLimits.MaxFileBytes"/> is accepted.
    /// </summary>
    [Fact]
    public void Validate_FileExactlyAtLimit_Passes()
    {
        var path = WriteFile("exact.json", MinimalJson);
        var limits = new ParseLimits { MaxFileBytes = new FileInfo(path).Length };

        ProfileLoader.Validate(path, limits);
    }

    /// <summary>
    /// Verifies that a non-positive <see cref="ParseLimits.MaxFileBytes"/> is rejected before the file is inspected.
    /// </summary>
    [Fact]
    public void Validate_ZeroMaxFileBytes_ThrowsArgumentOutOfRange()
    {
        var path = WriteFile("zero.json", MinimalJson);
        var limits = new ParseLimits { MaxFileBytes = 0 };

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => ProfileLoader.Validate(path, limits));

        Assert.Equal(nameof(ParseLimits.MaxFileBytes), ex.ParamName);
    }

    /// <summary>
    /// Verifies that <see cref="SpeedscopeParser.ParseFile(string, CancellationToken, ParseLimits?)"/> applies the extension guard.
    /// </summary>
    [Fact]
    public void SpeedscopeParserParseFile_UnsupportedExtension_ThrowsNotSupported()
    {
        var path = WriteFile("stacks.txt", MinimalJson);

        Assert.Throws<NotSupportedException>(() => SpeedscopeParser.ParseFile(path));
    }

    /// <summary>
    /// Verifies that <see cref="SpeedscopeParser.ParseFile(string, CancellationToken, ParseLimits?)"/> applies the size guard from its limits argument.
    /// </summary>
    [Fact]
    public void SpeedscopeParserParseFile_FileAboveConfiguredLimit_ThrowsParseLimitExceeded()
    {
        var path = WriteFile("limited.json", MinimalJson);
        var limits = new ParseLimits { MaxFileBytes = 1 };

        Assert.Throws<ParseLimitExceededException>(() => SpeedscopeParser.ParseFile(path, limits: limits));
    }

    /// <summary>
    /// Verifies that a valid file within limits still parses end to end after the guards run.
    /// </summary>
    [Fact]
    public void SpeedscopeParserParseFile_ValidFile_ReturnsTree()
    {
        var path = WriteFile("valid.speedscope.json", MinimalJson);

        var root = SpeedscopeParser.ParseFile(path);

        Assert.Equal(1, root.Value);
    }

    private string WriteFile(string fileName, string content)
    {
        var path = Path.Combine(_tempDir, fileName);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
        return path;
    }
}

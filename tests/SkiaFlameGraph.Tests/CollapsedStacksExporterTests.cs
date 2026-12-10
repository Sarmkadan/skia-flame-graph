using System;
using System.IO;
using SkiaFlameGraph.Core.Models;
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Unit tests for <see cref="CollapsedStacksExporter"/> covering base-directory containment and frame name round trips.
/// </summary>
public class CollapsedStacksExporterTests : ICollapsedStacksExporterTests, IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "skia-collapsed-export-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Removes the temporary directory tree created by a test.
    /// </summary>
    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    /// <summary>
    /// Verifies that "../out-evil/x.txt" is rejected for base "out" and that nothing is written to the sibling directory.
    /// </summary>
    [Fact]
    public void ExportToFile_SiblingPrefixPath_IsRejected()
    {
        // Arrange
        var baseDirectory = Path.Combine(_tempRoot, "out");
        Directory.CreateDirectory(baseDirectory);
        var root = BuildSampleTree();
        var exporter = new CollapsedStacksExporter();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => exporter.ExportToFile(root, "../out-evil/x.txt", baseDirectory));
        Assert.False(File.Exists(Path.Combine(_tempRoot, "out-evil", "x.txt")));
    }

    /// <summary>
    /// Verifies that a file path resolving to the base directory itself is rejected, since it is not a file.
    /// </summary>
    [Fact]
    public void ExportToFile_BaseDirectoryItself_IsRejected()
    {
        // Arrange
        var baseDirectory = Path.Combine(_tempRoot, "out");
        Directory.CreateDirectory(baseDirectory);
        var root = BuildSampleTree();
        var exporter = new CollapsedStacksExporter();

        // Act & Assert
        Assert.Throws<ArgumentException>(() => exporter.ExportToFile(root, ".", baseDirectory));
    }

    /// <summary>
    /// Verifies that "sub/file.txt" is accepted, creating the subdirectory and writing the same text as <c>ExportToString</c>.
    /// </summary>
    [Fact]
    public void ExportToFile_SubdirectoryPath_IsAccepted()
    {
        // Arrange
        var baseDirectory = Path.Combine(_tempRoot, "out");
        var root = BuildSampleTree();
        var exporter = new CollapsedStacksExporter();

        // Act
        exporter.ExportToFile(root, "sub/file.txt", baseDirectory);

        // Assert
        var written = Path.Combine(baseDirectory, "sub", "file.txt");
        Assert.True(File.Exists(written));
        Assert.Equal(exporter.ExportToString(root), File.ReadAllText(written));
    }

    /// <summary>
    /// Verifies that frame names containing spaces survive an export followed by a parse, with each name intact.
    /// </summary>
    [Fact]
    public void ExportToString_NamesWithSpaces_RoundTripThroughParser()
    {
        // Arrange
        var root = BuildSampleTree();

        // Act
        var exported = new CollapsedStacksExporter().ExportToString(root);
        var lines = exported.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        var parsed = CollapsedStacksParser.Parse(lines);

        // Assert
        Assert.Equal("root;void Foo(int a);bar baz 5", Assert.Single(lines));

        // The parser places every stack under a synthetic root, so the exported "root" frame is its only child.
        var exportedRoot = Assert.Single(parsed.Children);
        Assert.Equal("root", exportedRoot.Name);

        var foo = Assert.Single(exportedRoot.Children);
        Assert.Equal("void Foo(int a)", foo.Name);

        var bar = Assert.Single(foo.Children);
        Assert.Equal("bar baz", bar.Name);
        Assert.Equal(5, bar.Value);
    }

    private static FlameNode BuildSampleTree()
    {
        var root = new FlameNode("root") { Value = 5 };
        var foo = root.AddChild("void Foo(int a)");
        foo.Value = 5;
        var bar = foo.AddChild("bar baz");
        bar.Value = 5;
        return root;
    }
}

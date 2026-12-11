using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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

    /// <summary>
    /// Verifies that a root with self time is written as a stack line consisting of only its name, with its self value.
    /// </summary>
    [Fact]
    public void ExportToString_RootWithSelfTime_WritesRootOnlyLine()
    {
        // Arrange: root self = 5 - 2 = 3.
        var root = new FlameNode("root") { Value = 5 };
        root.AddChild("child").Value = 2;

        // Act
        var lines = SplitLines(new CollapsedStacksExporter().ExportToString(root));

        // Assert
        Assert.Contains("root 3", lines);
        Assert.Contains("root;child 2", lines);
        Assert.Equal(2, lines.Length);
    }

    /// <summary>
    /// Verifies that only nodes with a positive self value produce lines, so a pure intermediate frame (self 0) is omitted.
    /// </summary>
    [Fact]
    public void ExportToString_PureIntermediateFrame_ProducesNoLine()
    {
        // Arrange: root and mid have no self time; all 5 units belong to leaf.
        var root = new FlameNode("root") { Value = 5 };
        var mid = root.AddChild("mid");
        mid.Value = 5;
        mid.AddChild("leaf").Value = 5;

        // Act
        var lines = SplitLines(new CollapsedStacksExporter().ExportToString(root));

        // Assert
        Assert.Equal(new[] { "root;mid;leaf 5" }, lines);
    }

    /// <summary>
    /// Verifies that a fractional self value is written with invariant culture ("1.5") even when the current culture uses a comma decimal separator.
    /// </summary>
    [Fact]
    public void ExportToString_CommaDecimalCurrentCulture_WritesInvariantDecimal()
    {
        // Arrange
        var root = new FlameNode("root") { Value = 1.5 };
        var previous = CultureInfo.CurrentCulture;
        string output;

        // Act
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            output = new CollapsedStacksExporter().ExportToString(root);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        // Assert
        Assert.Equal("root 1.5" + Environment.NewLine, output);
    }

    /// <summary>
    /// Verifies that ';' and newline characters in frame names are replaced so each self-time stack stays on one line
    /// and the line count equals the number of self-time stacks.
    /// </summary>
    [Fact]
    public void ExportToString_NamesWithSeparatorAndNewline_AreSanitizedToOneLinePerStack()
    {
        // Arrange: two self-time stacks, so exactly two lines are expected.
        var root = new FlameNode("a;b\nc") { Value = 5 };
        root.AddChild("d\re;f").Value = 3;

        // Act
        var lines = SplitLines(new CollapsedStacksExporter().ExportToString(root));

        // Assert
        Assert.Equal(2, lines.Length);
        Assert.Equal(new[] { "a_b_c 2", "a_b_c;d_e_f 3" }, lines);
    }

    /// <summary>
    /// Verifies that exporting then parsing a three-level tree with siblings reproduces the same inclusive total for every call path.
    /// </summary>
    [Fact]
    public void ExportToString_ThreeLevelTreeWithSiblings_ParseReproducesTotalsPerPath()
    {
        // Arrange
        var tree = new FlameNode("root") { Value = 12 };
        var a = tree.AddChild("A");
        a.Value = 7;
        a.AddChild("A1").Value = 4;
        a.AddChild("A2").Value = 2;
        var b = tree.AddChild("B");
        b.Value = 5;
        b.AddChild("B1").Value = 5;

        // Act
        var parsed = CollapsedStacksParser.Parse(SplitLines(new CollapsedStacksExporter().ExportToString(tree)));

        // Assert
        Assert.Equal(tree.TotalNodeCount(), parsed.TotalNodeCount() - 1);
        var exportedRoot = Assert.Single(parsed.Children);
        var expected = TotalsByPath(tree, string.Empty).OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
        var actual = TotalsByPath(exportedRoot, string.Empty).OrderBy(p => p.Key, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// Verifies that <see cref="CollapsedStacksExporter.ExportToFile(FlameNode, string)"/> replaces existing file content
    /// instead of appending to it.
    /// </summary>
    [Fact]
    public void ExportToFile_ExistingFile_IsOverwritten()
    {
        // Arrange
        Directory.CreateDirectory(_tempRoot);
        var path = Path.Combine(_tempRoot, "stacks.txt");
        File.WriteAllText(path, "stale line that must be replaced 99" + Environment.NewLine);
        var root = BuildSampleTree();
        var expected = new CollapsedStacksExporter().ExportToString(root);

        // Act
        CollapsedStacksExporter.ExportToFile(root, path);

        // Assert
        Assert.Equal(expected, File.ReadAllText(path));
    }

    private static string[] SplitLines(string text) =>
        text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

    private static List<KeyValuePair<string, double>> TotalsByPath(FlameNode node, string prefix)
    {
        var path = prefix.Length == 0 ? node.Name : prefix + ";" + node.Name;
        var result = new List<KeyValuePair<string, double>> { new(path, node.Value) };
        foreach (var child in node.Children)
            result.AddRange(TotalsByPath(child, path));
        return result;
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

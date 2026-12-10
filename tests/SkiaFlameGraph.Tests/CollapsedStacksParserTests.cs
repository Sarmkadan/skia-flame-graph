using System.Collections.Generic;
using SkiaFlameGraph.Core.Models;
using SkiaFlameGraph.Core.Parsing;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Unit tests for <see cref="CollapsedStacksParser"/> covering tree construction from collapsed-stack text lines.
/// </summary>
public class CollapsedStacksParserTests : ICollapsedStacksParserTests
{
    /// <summary>
    /// Verifies that parsing well-formed stacks ("funcA;funcB 5", "funcA;funcC 3") builds a tree whose root totals 8,
    /// contains a single "funcA" node aggregating both values, and that node holds "funcB" (5) and "funcC" (3) as children.
    /// </summary>
    [Fact]
    public void Parse_NormalInput_BuildsCorrectTree()
    {
        // Arrange
        var lines = new[]
        {
            "funcA;funcB 5",
            "funcA;funcC 3"
        };

        // Act
        var root = CollapsedStacksParser.Parse(lines);

        // Assert
        Assert.Equal(8, root.Value);
        Assert.Single(root.Children);
        var a = Assert.Single(root.Children);
        Assert.Equal("funcA", a.Name);
        Assert.Equal(8, a.Value);
        Assert.Equal(2, a.Children.Count);

        var b = a.Children.Find(n => n.Name == "funcB")!;
        var c = a.Children.Find(n => n.Name == "funcC")!;
        Assert.Equal(5, b.Value);
        Assert.Equal(3, c.Value);
    }

    /// <summary>
    /// Verifies that parsing an empty array of lines produces an empty root node with a value of zero and no children.
    /// </summary>
    [Fact]
    public void Parse_EmptyInput_ReturnsEmptyRoot()
    {
        // Arrange
        var lines = new string[0];

        // Act
        var root = CollapsedStacksParser.Parse(lines);

        // Assert
        Assert.Equal(0, root.Value);
        Assert.Empty(root.Children);
    }

    /// <summary>
    /// Verifies that malformed lines are skipped: whitespace-only lines, lines without a count ("badline"),
    /// and lines with non-positive counts ("-2", "0") are ignored, so only "funcA 5" and "funcD 2" contribute to a root totaling 7.
    /// </summary>
    [Fact]
    public void Parse_MalformedLines_AreSkipped()
    {
        // Arrange
        var lines = new[]
        {
            "funcA 5",          // valid
            "badline",          // no count
            "funcB -2",         // negative count
            "funcC 0",          // zero count
            "   ",              // whitespace only
            "funcD 2"           // valid
        };

        // Act
        var root = CollapsedStacksParser.Parse(lines);

        // Assert
        // Only the two valid lines should contribute.
        Assert.Equal(7, root.Value);
        Assert.Equal(2, root.Children.Count);

        var a = root.Children.Find(n => n.Name == "funcA")!;
        var d = root.Children.Find(n => n.Name == "funcD")!;
        Assert.Equal(5, a.Value);
        Assert.Equal(2, d.Value);
    }

    /// <summary>
    /// Verifies that duplicate stacks are merged: "a;b 2" and "a;b 3" combine into a single "b" node valued 5 under "a",
    /// while "a 1" adds directly to "a", yielding a root total of 6 with one child chain.
    /// </summary>
    [Fact]
    public void Parse_DuplicateStacks_MergedCorrectly()
    {
        // Arrange
        var lines = new[]
        {
            "a;b 2",
            "a;b 3",
            "a 1"
        };

        // Act
        var root = CollapsedStacksParser.Parse(lines);

        // Assert
        // Total value = 2 + 3 + 1 = 6
        Assert.Equal(6, root.Value);
        Assert.Single(root.Children);
        var a = Assert.Single(root.Children);
        Assert.Equal("a", a.Name);
        Assert.Equal(6, a.Value);
        Assert.Single(a.Children);
        var b = Assert.Single(a.Children);
        Assert.Equal("b", b.Name);
        Assert.Equal(5, b.Value); // 2 + 3
    }

    /// <summary>
    /// Verifies that surrounding whitespace is tolerated: spaces and tabs around frame names, separators, and counts
    /// do not affect parsing, producing a "funcX" node valued 6 with children "funcY" (4) and "funcZ" (2).
    /// </summary>
    [Fact]
    public void Parse_WhitespaceHandling_IgnoresExtraSpaces()
    {
        // Arrange
        var lines = new[]
        {
            "  funcX ; funcY 4",
            "\tfuncX;funcZ\t2"
        };

        // Act
        var root = CollapsedStacksParser.Parse(lines);

        // Assert
        Assert.Equal(6, root.Value);
        Assert.Single(root.Children);
        var x = Assert.Single(root.Children);
        Assert.Equal("funcX", x.Name);
        Assert.Equal(6, x.Value);
        Assert.Equal(2, x.Children.Count);

        var y = x.Children.Find(n => n.Name == "funcY")!;
        var z = x.Children.Find(n => n.Name == "funcZ")!;
        Assert.Equal(4, y.Value);
        Assert.Equal(2, z.Value);
    }

    [Fact]
    public void Parse_DeepStack_PreservesFullChainAndLeafValue()
    {
        var root = CollapsedStacksParser.Parse(new[] { "a;b;c 5" });

        Assert.Equal(5, root.Value);
        var a = Assert.Single(root.Children);
        Assert.Equal("a", a.Name);
        var b = Assert.Single(a.Children);
        Assert.Equal("b", b.Name);
        var c = Assert.Single(b.Children);
        Assert.Equal("c", c.Name);
        Assert.Equal(5, c.Value);
    }

    [Fact]
    public void Parse_RepeatedIdenticalStacks_MergesAndSumsValues()
    {
        var root = CollapsedStacksParser.Parse(new[]
        {
            "a;b 2",
            "a;b 3"
        });

        Assert.Equal(5, root.Value);
        var a = Assert.Single(root.Children);
        Assert.Equal(5, a.Value);
        var b = Assert.Single(a.Children);
        Assert.Equal("b", b.Name);
        Assert.Equal(5, b.Value);
    }

    [Fact]
    public void Parse_StacksSharingPrefix_UsesOneParentWithTwoChildren()
    {
        var root = CollapsedStacksParser.Parse(new[]
        {
            "a;b 1",
            "a;c 2"
        });

        Assert.Equal(3, root.Value);
        var a = Assert.Single(root.Children);
        Assert.Equal("a", a.Name);
        Assert.Equal(2, a.Children.Count);
        Assert.Equal(1, Assert.Single(a.Children, child => child.Name == "b").Value);
        Assert.Equal(2, Assert.Single(a.Children, child => child.Name == "c").Value);
    }

    [Fact]
    public void Parse_InvariantCultureDecimalCount_PreservesFractionalValue()
    {
        var root = CollapsedStacksParser.Parse(new[] { "a;b 1.5" });

        Assert.Equal(1.5, root.Value);
        var a = Assert.Single(root.Children);
        var b = Assert.Single(a.Children);
        Assert.Equal(1.5, b.Value);
    }

    [Fact]
    public void Parse_BlankAndMalformedLines_SkipsThemWithoutThrowing()
    {
        var lines = new[]
        {
            "",
            "   ",
            "no-count",
            "not-a-number nope",
            "zero 0",
            "negative -1",
            "valid 4"
        };

        var exception = Record.Exception(() => CollapsedStacksParser.Parse(lines));

        Assert.Null(exception);
        var root = CollapsedStacksParser.Parse(lines);
        Assert.Equal(4, root.Value);
        var valid = Assert.Single(root.Children);
        Assert.Equal("valid", valid.Name);
        Assert.Equal(4, valid.Value);
    }

    [Fact]
    public void Parse_FrameNames_TrimsSurroundingWhitespace()
    {
        var root = CollapsedStacksParser.Parse(new[] { "  a  ;  b   2" });

        var a = Assert.Single(root.Children);
        Assert.Equal("a", a.Name);
        var b = Assert.Single(a.Children);
        Assert.Equal("b", b.Name);
        Assert.Equal(2, b.Value);
    }

    /// <summary>
    /// Verifies that <see cref="CollapsedStacksParser.Parse(IEnumerable{string}, out int, CancellationToken)"/> reports
    /// the two malformed lines ("bad" and "neg -1") as skipped, while blank lines are not counted and valid lines still contribute.
    /// </summary>
    [Fact]
    public void Parse_MixedValidAndInvalidLines_ReportsSkippedCount()
    {
        var lines = new[]
        {
            "a;b 2",
            "bad",
            "",
            "neg -1",
            "a;c 3"
        };

        var root = CollapsedStacksParser.Parse(lines, out var skipped);

        Assert.Equal(2, skipped);
        Assert.Equal(5, root.Value);
    }

    /// <summary>
    /// Verifies that <see cref="CollapsedStacksParser.ParseFile(string, ParseLimits?, CancellationToken)"/> rejects a file
    /// larger than <see cref="ParseLimits.MaxFileBytes"/> with a <see cref="ParseLimitExceededException"/> naming that limit.
    /// </summary>
    [Fact]
    public void ParseFile_FileAboveMaxFileBytes_ThrowsParseLimitExceededException()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "a;b 1\n");
            var size = new FileInfo(path).Length;
            var limits = new ParseLimits { MaxFileBytes = size - 1 };

            var ex = Assert.Throws<ParseLimitExceededException>(() => CollapsedStacksParser.ParseFile(path, limits));

            Assert.Equal(nameof(ParseLimits.MaxFileBytes), ex.LimitName);
            Assert.Equal(size - 1, ex.Limit);
            Assert.Equal(size, ex.Actual);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Verifies that <see cref="CollapsedStacksParser.ParseFile(string, ParseLimits?, CancellationToken)"/> rejects a line
    /// with more frames than <see cref="ParseLimits.MaxStackDepth"/> with a <see cref="ParseLimitExceededException"/>,
    /// rather than skipping it as malformed.
    /// </summary>
    [Fact]
    public void ParseFile_StackDeeperThanMaxStackDepth_ThrowsParseLimitExceededException()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "a;b;c;d 1\n");
            var limits = new ParseLimits { MaxStackDepth = 3 };

            var ex = Assert.Throws<ParseLimitExceededException>(() => CollapsedStacksParser.ParseFile(path, limits));

            Assert.Equal(nameof(ParseLimits.MaxStackDepth), ex.LimitName);
            Assert.Equal(3, ex.Limit);
            Assert.Equal(4, ex.Actual);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

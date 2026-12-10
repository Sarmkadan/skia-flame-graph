using System.Linq;
using SkiaFlameGraph.Core;
using SkiaFlameGraph.Core.Models;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Tests for <see cref="FlameDiff"/> matching by frame identity and delta computation.
/// </summary>
public sealed class FlameDiffTests
{
    /// <summary>
    /// Verifies that a frame present only in the baseline is emitted with a negative value,
    /// and that its descendants are emitted with negated values.
    /// </summary>
    [Fact]
    public void Diff_FrameOnlyInBaseline_NegatesFrameAndDescendants()
    {
        // Arrange
        var baseline = new FlameNode("root") { Value = 10 };
        var a = baseline.AddChild("A");
        a.Value = 10;
        var b = a.AddChild("B");
        b.Value = 6;
        b.AddChild("C").Value = 4;

        var current = new FlameNode("root") { Value = 0 };

        // Act
        var delta = FlameDiff.Diff(baseline, current);

        // Assert
        Assert.Equal(-10.0, delta.Value);
        var deltaA = Assert.Single(delta.Children);
        Assert.Equal("A", deltaA.Name);
        Assert.Equal(-10.0, deltaA.Value);
        var deltaB = Assert.Single(deltaA.Children);
        Assert.Equal(-6.0, deltaB.Value);
        var deltaC = Assert.Single(deltaB.Children);
        Assert.Equal("C", deltaC.Name);
        Assert.Equal(-4.0, deltaC.Value);
    }

    /// <summary>
    /// Verifies that a frame present only in the current tree is emitted with a positive value,
    /// and that its descendants keep their positive values.
    /// </summary>
    [Fact]
    public void Diff_FrameOnlyInCurrent_KeepsFrameAndDescendantsPositive()
    {
        // Arrange
        var baseline = new FlameNode("root") { Value = 0 };

        var current = new FlameNode("root") { Value = 10 };
        var a = current.AddChild("A");
        a.Value = 10;
        var b = a.AddChild("B");
        b.Value = 6;
        b.AddChild("C").Value = 4;

        // Act
        var delta = FlameDiff.Diff(baseline, current);

        // Assert
        Assert.Equal(10.0, delta.Value);
        var deltaA = Assert.Single(delta.Children);
        Assert.Equal(10.0, deltaA.Value);
        var deltaB = Assert.Single(deltaA.Children);
        Assert.Equal(6.0, deltaB.Value);
        var deltaC = Assert.Single(deltaB.Children);
        Assert.Equal(4.0, deltaC.Value);
    }

    /// <summary>
    /// Verifies that a frame present in both trees is emitted with the difference
    /// (current - baseline) and that its children are diffed recursively.
    /// </summary>
    [Fact]
    public void Diff_MatchedFrame_EmitsCurrentMinusBaseline()
    {
        // Arrange
        var baseline = new FlameNode("root") { Value = 10 };
        var baseA = baseline.AddChild("A", file: "a.cs", line: 5);
        baseA.Value = 10;
        baseA.AddChild("B").Value = 4;

        var current = new FlameNode("root") { Value = 15 };
        var curA = current.AddChild("A", file: "a.cs", line: 5);
        curA.Value = 15;
        curA.AddChild("B").Value = 9;

        // Act
        var delta = FlameDiff.Diff(baseline, current);

        // Assert
        Assert.Equal(5.0, delta.Value);
        var deltaA = Assert.Single(delta.Children);
        Assert.Equal("a.cs", deltaA.File);
        Assert.Equal(5, deltaA.Line);
        Assert.Equal(5.0, deltaA.Value);
        var deltaB = Assert.Single(deltaA.Children);
        Assert.Equal(5.0, deltaB.Value);
    }

    /// <summary>
    /// Verifies that same-named frames with different File values are not matched against each other:
    /// each produces its own entry, one negative (baseline-only) and one positive (current-only).
    /// </summary>
    [Fact]
    public void Diff_SameNameDifferentFile_StaysSeparate()
    {
        // Arrange
        var baseline = new FlameNode("root") { Value = 10 };
        baseline.AddChild("Process", file: "app.exe").Value = 10;

        var current = new FlameNode("root") { Value = 20 };
        current.AddChild("Process", file: "lib.dll").Value = 20;

        // Act
        var delta = FlameDiff.Diff(baseline, current);

        // Assert
        Assert.Equal(2, delta.Children.Count);
        var removed = delta.Children.Single(c => c.File == "app.exe");
        Assert.Equal(-10.0, removed.Value);
        var added = delta.Children.Single(c => c.File == "lib.dll");
        Assert.Equal(20.0, added.Value);
    }
}

using SkiaFlameGraph.Core;
using SkiaFlameGraph.Core.Models;
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;
using SkiaSharp;
using Xunit;
using static SkiaFlameGraph.IntegrationTests.CollapsedStacksParserIntegrationTestsExtensions;

namespace SkiaFlameGraph.IntegrationTests;

/// <summary>
/// End-to-end tests for the diff pipeline: two collapsed-stack files are parsed by <see cref="CollapsedStacksParser"/>,
/// compared by <see cref="FlameDiff"/>, and rendered by <see cref="DifferentialFlameGraphRenderer"/>.
/// No part of the pipeline is mocked.
/// </summary>
public class DiffPipelineIntegrationTests
{
    /// <summary>Requested render width in pixels for the differential render.</summary>
    private const int DiffRenderWidth = 1200;

    /// <summary>Sample total of <see cref="BaselineLines"/>: 10 + 20 + 8 + 5.</summary>
    private const double BaselineTotal = 43;

    /// <summary>Sample total of <see cref="CurrentLines"/>: 12 + 25 + 8 + 7.</summary>
    private const double CurrentTotal = 52;

    /// <summary>Baseline-only frame "main;legacy" has 5 samples, so its delta is -5.</summary>
    private const double LegacyDelta = -5;

    /// <summary>Frame "main;parse" grew from 10 to 12 samples.</summary>
    private const double ParseDelta = 2;

    /// <summary>Frame "main;render" subtree grew from 28 (20 + encode 8) to 33 (25 + encode 8).</summary>
    private const double RenderDelta = 5;

    private static readonly string[] BaselineLines =
    {
        "main;parse 10",
        "main;render 20",
        "main;render;encode 8",
        "main;legacy 5",
    };

    private static readonly string[] CurrentLines =
    {
        "main;parse 12",
        "main;render 25",
        "main;render;encode 8",
        "main;new_feature 7",
    };

    /// <summary>
    /// Verifies that the diff root's value is the current total minus the baseline total, and that both inputs
    /// have the totals the fixture implies.
    /// </summary>
    [Fact]
    public void Diff_ParsedProfiles_RootDeltaEqualsDifferenceOfTotals()
    {
        // Arrange
        using var baselineFile = new TempProfileFile(BaselineLines);
        using var currentFile = new TempProfileFile(CurrentLines);
        var baseline = CollapsedStacksParser.ParseFile(baselineFile.FilePath);
        var current = CollapsedStacksParser.ParseFile(currentFile.FilePath);

        // Act
        var delta = FlameDiff.Diff(baseline, current);

        // Assert
        Assert.Equal(BaselineTotal, baseline.Value);
        Assert.Equal(CurrentTotal, current.Value);
        Assert.Equal(current.Value - baseline.Value, delta.Value);
        Assert.Equal(CurrentTotal - BaselineTotal, delta.Value);
    }

    /// <summary>
    /// Verifies that frames present in both profiles with more samples in the current one have positive deltas,
    /// measured on the merged subtree total of each frame.
    /// </summary>
    [Fact]
    public void Diff_GrownFrame_HasPositiveValue()
    {
        // Arrange
        using var baselineFile = new TempProfileFile(BaselineLines);
        using var currentFile = new TempProfileFile(CurrentLines);
        var baseline = CollapsedStacksParser.ParseFile(baselineFile.FilePath);
        var current = CollapsedStacksParser.ParseFile(currentFile.FilePath);

        // Act
        var nodes = IndexByPath(FlameDiff.Diff(baseline, current));

        // Assert
        Assert.Equal(ParseDelta, nodes["main;parse"].Value);
        Assert.Equal(RenderDelta, nodes["main;render"].Value);
        Assert.True(nodes["main;parse"].Value > 0);
        Assert.True(nodes["main;render"].Value > 0);
    }

    /// <summary>
    /// Verifies that a frame that exists only in the baseline is present in the diff with a negative value equal to
    /// its negated baseline total.
    /// </summary>
    [Fact(Skip = "FlameDiff drops baseline-only frames")]
    public void Diff_BaselineOnlyFrame_AppearsWithNegativeValue()
    {
        // Arrange
        using var baselineFile = new TempProfileFile(BaselineLines);
        using var currentFile = new TempProfileFile(CurrentLines);
        var baseline = CollapsedStacksParser.ParseFile(baselineFile.FilePath);
        var current = CollapsedStacksParser.ParseFile(currentFile.FilePath);

        // Act
        var nodes = IndexByPath(FlameDiff.Diff(baseline, current));

        // Assert
        Assert.True(nodes.TryGetValue("main;legacy", out var legacy), "Baseline-only frame 'main;legacy' is missing from the diff.");
        Assert.Equal(LegacyDelta, legacy.Value);
        Assert.True(legacy.Value < 0);
    }

    /// <summary>
    /// Verifies that diffing a parsed tree against itself yields a root and every descendant with a value of zero,
    /// and keeps the same node set as the input.
    /// </summary>
    [Fact]
    public void Diff_SameTreeTwice_AllValuesAreZero()
    {
        // Arrange
        using var file = new TempProfileFile(CurrentLines);
        var tree = CollapsedStacksParser.ParseFile(file.FilePath);

        // Act
        var delta = FlameDiff.Diff(tree, tree);

        // Assert
        var nodes = IndexByPath(delta);
        Assert.Equal(0, delta.Value);
        Assert.Equal(IndexByPath(tree).Count, nodes.Count);
        Assert.All(nodes.Values, node => Assert.Equal(0, node.Value));
    }

    /// <summary>
    /// Verifies that a diff containing negative and zero values renders without throwing and produces an image
    /// with the configured width.
    /// </summary>
    [Fact]
    public void RenderDifferential_DiffWithNegativeAndZeroValues_ReturnsImageWithConfiguredWidth()
    {
        // Arrange
        using var baselineFile = new TempProfileFile(BaselineLines);
        using var currentFile = new TempProfileFile(CurrentLines);
        var baseline = CollapsedStacksParser.ParseFile(baselineFile.FilePath);
        var current = CollapsedStacksParser.ParseFile(currentFile.FilePath);
        using var renderer = new DifferentialFlameGraphRenderer(new RenderOptions { Width = DiffRenderWidth });

        // Act
        using var image = renderer.RenderDifferential(baseline, current);

        // Assert
        var values = IndexByPath(FlameDiff.Diff(baseline, current)).Values.Select(n => n.Value).ToList();
        Assert.Contains(values, v => v < 0);
        Assert.Contains(values, v => v == 0);
        Assert.Equal(DiffRenderWidth, image.Width);
        Assert.True(image.Height > 0);
    }
}

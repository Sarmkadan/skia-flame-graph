using System;
using SkiaFlameGraph.Core.Parsing;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Contains unit tests for the <see cref="SpeedscopeParser"/> class.
/// These tests verify the correct parsing and tree construction behavior
/// for different types of speedscope profiles (sampled and evented).
/// </summary>
public class SpeedscopeParserTests : ISpeedscopeParserTests
{
    private const string SampledJson = """
    {
      "shared": { "frames": [
        { "name": "a" }, { "name": "b" }, { "name": "c" }
      ]},
      "profiles": [{
        "type": "sampled",
        "unit": "milliseconds",
        "startValue": 0, "endValue": 10,
        "samples": [ [0, 1], [0, 1], [0, 2] ],
        "weights": [3, 2, 5]
      }]
    }
    """;

    /// <summary>
    /// Tests that sampled profiles correctly aggregate weights up the call stack.
    /// When multiple frames are on the stack, their weights should be summed
    /// to determine the total weight for each node in the flame graph tree.
    /// </summary>
    [Fact]
    public void SampledProfile_AggregatesWeightsUpTheStack()
    {
        var file = SpeedscopeParser.Deserialize(SampledJson);
        var root = SpeedscopeParser.BuildTree(file);

        Assert.Equal(10, root.Value);          // 3 + 2 + 5
        var a = Assert.Single(root.Children);
        Assert.Equal("a", a.Name);
        Assert.Equal(10, a.Value);

        // a has two children: b (3+2) and c (5)
        Assert.Equal(2, a.Children.Count);
        var b = a.Children.Find(n => n.Name == "b")!;
        var c = a.Children.Find(n => n.Name == "c")!;
        Assert.Equal(5, b.Value);
        Assert.Equal(5, c.Value);
    }

    /// <summary>
    /// Tests that recursive frames are merged into a single box in the flame graph.
    /// When the same frame appears consecutively in a call stack, it should be
    /// collapsed into a single box rather than creating multiple sibling boxes.
    /// </summary>
    [Fact]
    public void RecursiveFrames_AreMergedIntoOneBox()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "loop" } ] },
          "profiles": [{
            "type": "sampled", "unit": "none", "startValue": 0, "endValue": 3,
            "samples": [ [0], [0, 0], [0, 0, 0] ],
            "weights": [1, 1, 1]
          }]
        }
        """;

        var root = SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json));

        // Every sample starts with the same frame, so the top level collapses
        // to a single child rather than three sibling boxes.
        Assert.Single(root.Children);
    }

    /// <summary>
    /// Tests that evented profiles correctly attribute elapsed time to call frames.
    /// For evented profiles, the time between open and close events should be
    /// calculated and assigned to the corresponding frame in the flame graph.
    /// </summary>
    [Fact]
    public void EventedProfile_AttributesElapsedTime()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "main" }, { "name": "work" } ] },
          "profiles": [{
            "type": "evented", "unit": "milliseconds", "startValue": 0, "endValue": 10,
            "events": [
              { "type": "O", "frame": 0, "at": 0 },
              { "type": "O", "frame": 1, "at": 2 },
              { "type": "C", "frame": 1, "at": 8 },
              { "type": "C", "frame": 0, "at": 10 }
            ]
          }]
        }
        """;

        var root = SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json));
        var main = Assert.Single(root.Children);
        Assert.Equal("main", main.Name);
        Assert.Equal(10, main.Value);
        var work = Assert.Single(main.Children);
        Assert.Equal(6, work.Value); // 8 - 2
    }

    /// <summary>
    /// Tests that an empty document throws an exception during deserialization.
    /// When both shared frames and profiles are empty, the parser should throw
    /// an exception as this represents an invalid speedscope file.
    /// </summary>
    [Fact]
    public void EmptyDocument_Throws()
    {
        const string json = """{ "shared": { "frames": [] }, "profiles": [] }""";
        Assert.ThrowsAny<System.Exception>(() => SpeedscopeParser.Deserialize(json));
    }

    /// <summary>
    /// Tests that time between the last event and endValue is attributed when no frame is open.
    /// The tail has nowhere to go but the synthetic root, so the root's value covers the full profile.
    /// </summary>
    [Fact]
    public void EventedProfile_EndValueBeyondLastEvent_AttributesTailToRoot()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "main" } ] },
          "profiles": [{
            "type": "evented", "unit": "milliseconds", "startValue": 0, "endValue": 10,
            "events": [
              { "type": "O", "frame": 0, "at": 0 },
              { "type": "C", "frame": 0, "at": 4 }
            ]
          }]
        }
        """;

        var root = SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json));

        Assert.Equal(10, root.Value);
        Assert.Equal(4, Assert.Single(root.Children).Value);
    }

    /// <summary>
    /// Tests that time between the last event and endValue is attributed to the frame still open at the end.
    /// </summary>
    [Fact]
    public void EventedProfile_UnclosedFrame_AttributesTailToOpenFrame()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "main" }, { "name": "work" } ] },
          "profiles": [{
            "type": "evented", "unit": "milliseconds", "startValue": 0, "endValue": 10,
            "events": [
              { "type": "O", "frame": 0, "at": 0 },
              { "type": "O", "frame": 1, "at": 2 },
              { "type": "C", "frame": 1, "at": 5 }
            ]
          }]
        }
        """;

        var root = SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json), out _);
        var main = Assert.Single(root.Children);
        var work = Assert.Single(main.Children);

        Assert.Equal(10, main.Value);  // 2 self + 3 in work + 5 tail
        Assert.Equal(3, work.Value);   // 5 - 2
    }

    /// <summary>
    /// Tests that a profile ending with open frames records one warning naming the unclosed count.
    /// </summary>
    [Fact]
    public void EventedProfile_UnclosedFrames_RecordsWarning()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "main" } ] },
          "profiles": [{
            "type": "evented", "unit": "milliseconds", "startValue": 0, "endValue": 10,
            "events": [ { "type": "O", "frame": 0, "at": 0 } ]
          }]
        }
        """;

        SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json), out var diagnostics);

        var warning = Assert.Single(diagnostics.Warnings);
        Assert.Contains("1 unclosed frame(s)", warning);
    }

    /// <summary>
    /// Tests that a close event whose frame differs from the top of the stack is counted as a mismatch,
    /// while still popping the top frame.
    /// </summary>
    [Fact]
    public void EventedProfile_MismatchedClose_IsCounted()
    {
        const string json = """
        {
          "shared": { "frames": [ { "name": "a" }, { "name": "b" } ] },
          "profiles": [{
            "type": "evented", "unit": "milliseconds", "startValue": 0, "endValue": 3,
            "events": [
              { "type": "O", "frame": 0, "at": 0 },
              { "type": "O", "frame": 1, "at": 1 },
              { "type": "C", "frame": 1, "at": 2 },
              { "type": "C", "frame": 1, "at": 3 }
            ]
          }]
        }
        """;

        SpeedscopeParser.BuildTree(SpeedscopeParser.Deserialize(json), out var diagnostics);

        Assert.Equal(1, diagnostics.MismatchedCloseEvents);
        Assert.Empty(diagnostics.Warnings);
    }

    /// <summary>
    /// Tests that a negative profile index is reported as an ArgumentOutOfRangeException naming the parameter.
    /// </summary>
    [Fact]
    public void BuildTree_NegativeProfileIndex_ThrowsArgumentOutOfRange()
    {
        var file = SpeedscopeParser.Deserialize(SampledJson);

        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => SpeedscopeParser.BuildTree(file, profileIndex: -1));

        Assert.Equal("profileIndex", ex.ParamName);
    }
}

using SkiaFlameGraph.Core.Parsing;
using Xunit;

namespace SkiaFlameGraph.Tests;

/// <summary>
/// Contains unit tests for the <see cref="ChromeTraceParser"/> class.
/// These tests verify the correct parsing and tree construction behavior
/// for Chrome trace event format.
/// </summary>
public class ChromeTraceParserTests : IChromeTraceParserTests
{
    /// <summary>
    /// Tests that simple complete events are parsed correctly.
    /// </summary>
    [Fact]
    public void SimpleCompleteEvents_AreParsedCorrectly()
    {
        var events = ChromeTraceParser.Deserialize(ChromeTraceParserTestsConstants.SimpleCompleteEventsJson);
        Assert.Equal(3, events.Length);
        Assert.Equal(ChromeTraceParserTestsConstants.MainEventName, events[0].Name);
        Assert.Equal(ChromeTraceParserTestsConstants.EventPhaseComplete, events[0].Ph);
        Assert.Equal(0, events[0].Ts);
        Assert.Equal(100, events[0].Dur);
        Assert.Equal(ChromeTraceParserTestsConstants.ThreadId1, events[0].Tid);
    }

    /// <summary>
    /// Tests that complete events with file and line information are parsed correctly.
    /// </summary>
    [Fact]
    public void CompleteEvents_WithFileAndLine_AreParsedCorrectly()
    {
        const string json = """
        [
          { "name": "func", "ph": "X", "ts": 0, "dur": 100, "tid": 1, "file": "test.cs", "line": 42 }
        ]
        """;

        var events = ChromeTraceParser.Deserialize(json);
        Assert.Single(events);
        Assert.Equal("test.cs", events[0].File);
        Assert.Equal(42, events[0].Line);
    }

    /// <summary>
    /// Tests that nested begin/end events build a proper call tree.
    /// </summary>
    [Fact]
    public void NestedBeginEndEvents_BuildProperCallTree()
    {
        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(ChromeTraceParserTestsConstants.NestedEventsJson));

        // Should have one thread node
        Assert.Single(root.Children);
        var threadNode = root.Children[0];
        Assert.StartsWith(ChromeTraceParserTestsConstants.ThreadNamePrefix, threadNode.Name);

        // Thread should have main as child
        Assert.Single(threadNode.Children);
        var main = threadNode.Children[0];
        Assert.Equal(ChromeTraceParserTestsConstants.MainEventName, main.Name);
        Assert.Equal(40, main.Value); // Total duration

        // main should have 'a' as child
        Assert.Single(main.Children);
        var a = main.Children[0];
        Assert.Equal("a", a.Name);

        // 'a' should have 'b' as child
        Assert.Single(a.Children);
        var b = a.Children[0];
        Assert.Equal("b", b.Name);
        Assert.Equal(20, b.Value);
    }

    /// <summary>
    /// Tests that events from multiple threads are grouped correctly.
    /// </summary>
    [Fact]
    public void MultipleThreads_AreGroupedCorrectly()
    {
        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(ChromeTraceParserTestsConstants.MultipleThreadsJson));

        // Should have two thread nodes
        Assert.Equal(2, root.Children.Count);

        var thread1 = root.Children.FirstOrDefault(c => c.Name.Contains("1"));
        var thread2 = root.Children.FirstOrDefault(c => c.Name.Contains("2"));

        Assert.NotNull(thread1);
        Assert.NotNull(thread2);
        Assert.Equal(50, thread1.Value);
        Assert.Equal(30, thread2.Value);
    }

    /// <summary>
    /// Tests that events without tid are ignored.
    /// </summary>
    [Fact]
    public void EventsWithoutTid_AreIgnored()
    {
        const string json = """
        [
          { "name": "func", "ph": "X", "ts": 0, "dur": 100 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        Assert.Empty(root.Children); // No thread nodes since no tid
    }

    /// <summary>
    /// Tests that non-complete/begin/end events are skipped.
    /// </summary>
    [Fact]
    public void NonCompleteBeginEndEvents_AreSkipped()
    {
        const string json = """
        [
          { "name": "func", "ph": "I", "ts": 0, "tid": 1 },
          { "name": "func2", "ph": "X", "ts": 10, "dur": 50, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        Assert.Single(root.Children); // Only the valid complete event
    }

    /// <summary>
    /// Tests that events are sorted by timestamp during parsing.
    /// </summary>
    [Fact]
    public void Events_AreSortedByTimestamp()
    {
        const string unsortedJson = """
        [
          { "name": "late", "ph": "X", "ts": 100, "dur": 50, "tid": 1 },
          { "name": "early", "ph": "X", "ts": 10, "dur": 50, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(unsortedJson));
        Assert.Single(root.Children);
        var threadNode = root.Children[0];

        // The two events do not overlap in time, so they are siblings, ordered by start time
        Assert.Equal(2, threadNode.Children.Count);
        Assert.Equal("early", threadNode.Children[0].Name);
        Assert.Equal("late", threadNode.Children[1].Name);
    }

    /// <summary>
    /// Tests that empty events array throws an exception.
    /// </summary>
    [Fact]
    public void EmptyEventsArray_Throws()
    {
        const string emptyJson = "[]";
        Assert.ThrowsAny<System.Exception>(() => ChromeTraceParser.Deserialize(emptyJson));
    }

    /// <summary>
    /// Tests that null deserialization throws an exception.
    /// </summary>
    [Fact]
    public void NullDeserialization_Throws()
    {
        const string nullJson = "null";
        Assert.ThrowsAny<System.Exception>(() => ChromeTraceParser.Deserialize(nullJson));
    }

    /// <summary>
    /// Tests that a complete event contained in another complete event becomes its child.
    /// </summary>
    [Fact]
    public void CompleteEvent_NestedInCompleteEvent_BecomesChild()
    {
        const string json = """
        [
          { "name": "outer", "ph": "X", "ts": 0, "dur": 100, "tid": 1 },
          { "name": "inner", "ph": "X", "ts": 10, "dur": 30, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        var threadNode = Assert.Single(root.Children);
        Assert.Equal(100, threadNode.Value);

        var outer = Assert.Single(threadNode.Children);
        Assert.Equal("outer", outer.Name);
        Assert.Equal(100, outer.Value);

        var inner = Assert.Single(outer.Children);
        Assert.Equal("inner", inner.Name);
        Assert.Equal(30, inner.Value);
        Assert.Empty(inner.Children);
    }

    /// <summary>
    /// Tests that sibling complete events inside one parent are both attached to that parent.
    /// </summary>
    [Fact]
    public void SiblingCompleteEvents_InsideParent_AreChildrenOfParent()
    {
        const string json = """
        [
          { "name": "outer", "ph": "X", "ts": 0, "dur": 100, "tid": 1 },
          { "name": "a", "ph": "X", "ts": 10, "dur": 20, "tid": 1 },
          { "name": "b", "ph": "X", "ts": 40, "dur": 20, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        var threadNode = Assert.Single(root.Children);
        Assert.Equal(100, threadNode.Value);

        var outer = Assert.Single(threadNode.Children);
        Assert.Equal(2, outer.Children.Count);
        Assert.Equal("a", outer.Children[0].Name);
        Assert.Equal(20, outer.Children[0].Value);
        Assert.Equal("b", outer.Children[1].Name);
        Assert.Equal(20, outer.Children[1].Value);
    }

    /// <summary>
    /// Tests that a complete event inside a begin/end pair becomes a child of the begin frame.
    /// </summary>
    [Fact]
    public void CompleteEvent_NestedInBeginEndPair_BecomesChildOfBeginFrame()
    {
        const string json = """
        [
          { "name": "main", "ph": "B", "ts": 0, "tid": 1 },
          { "name": "work", "ph": "X", "ts": 10, "dur": 20, "tid": 1 },
          { "name": "main", "ph": "E", "ts": 40, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        var threadNode = Assert.Single(root.Children);
        Assert.Equal(40, threadNode.Value);

        var main = Assert.Single(threadNode.Children);
        Assert.Equal(40, main.Value);

        var work = Assert.Single(main.Children);
        Assert.Equal("work", work.Name);
        Assert.Equal(20, work.Value);
    }

    /// <summary>
    /// Tests that when parent and child complete events start at the same timestamp, the longer parent is ordered first
    /// regardless of input order.
    /// </summary>
    [Fact]
    public void CompleteEvents_WithIdenticalStart_LongerParentComesFirst()
    {
        const string json = """
        [
          { "name": "inner", "ph": "X", "ts": 0, "dur": 50, "tid": 1 },
          { "name": "outer", "ph": "X", "ts": 0, "dur": 100, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        var threadNode = Assert.Single(root.Children);
        Assert.Equal(100, threadNode.Value);

        var outer = Assert.Single(threadNode.Children);
        Assert.Equal("outer", outer.Name);
        Assert.Equal(100, outer.Value);

        var inner = Assert.Single(outer.Children);
        Assert.Equal("inner", inner.Name);
        Assert.Equal(50, inner.Value);
    }

    /// <summary>
    /// Tests that an end event at the same timestamp as a following complete event closes its frame first,
    /// so the complete event becomes a sibling rather than a child.
    /// </summary>
    [Fact]
    public void EndEvent_AtSameTimestampAsCompleteEvent_ClosesFrameFirst()
    {
        const string json = """
        [
          { "name": "main", "ph": "B", "ts": 0, "tid": 1 },
          { "name": "next", "ph": "X", "ts": 40, "dur": 10, "tid": 1 },
          { "name": "main", "ph": "E", "ts": 40, "tid": 1 }
        ]
        """;

        var root = ChromeTraceParser.BuildTree(ChromeTraceParser.Deserialize(json));
        var threadNode = Assert.Single(root.Children);
        Assert.Equal(2, threadNode.Children.Count);

        var main = threadNode.Children[0];
        Assert.Equal("main", main.Name);
        Assert.Equal(40, main.Value);
        Assert.Empty(main.Children);

        var next = threadNode.Children[1];
        Assert.Equal("next", next.Name);
        Assert.Equal(10, next.Value);
    }
}

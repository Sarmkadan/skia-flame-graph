using System.Globalization;
using SkiaFlameGraph.Core.Models;

namespace SkiaFlameGraph.Core.Parsing;

/// <summary>
/// Parser for Brendan Gregg's collapsed stack format.
/// Each line is of the form: frame1;frame2;frame3 123
/// where 123 is the count/value for that stack.
/// </summary>
public static class CollapsedStacksParser
{
    private const char FrameSeparator = ';';
    private static readonly char[] CountSeparators = { ' ', '\t' };
    /// <summary>
    /// Parses a collapsed stacks file into a flame graph tree.
    /// </summary>
    /// <param name="path">Path to the collapsed stacks file.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A FlameNode tree with "root" as the root node.</returns>
    public static FlameNode ParseFile(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        cancellationToken.ThrowIfCancellationRequested();

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Collapsed stacks file not found.", path);
        }

        return ParseCore(File.ReadLines(path), limits: null, out _, cancellationToken);
    }

    /// <summary>
    /// Parses a collapsed stacks file into a flame graph tree, enforcing <see cref="ParseLimits"/>.
    /// The file is streamed line by line, so only one line is held in memory at a time.
    /// </summary>
    /// <param name="path">Path to the collapsed stacks file.</param>
    /// <param name="limits">Resource limits to enforce, or <see langword="null"/> to use <see cref="ParseLimits.Default"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A FlameNode tree with "root" as the root node.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when a limit in <paramref name="limits"/> is zero or negative.</exception>
    /// <exception cref="FileNotFoundException">Thrown when no file exists at <paramref name="path"/>.</exception>
    /// <exception cref="ParseLimitExceededException">Thrown when the file is larger than <see cref="ParseLimits.MaxFileBytes"/>
    /// or a line has more frames than <see cref="ParseLimits.MaxStackDepth"/>.</exception>
    public static FlameNode ParseFile(string path, ParseLimits? limits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        cancellationToken.ThrowIfCancellationRequested();

        var effective = limits ?? ParseLimits.Default;
        effective.Validate();

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Collapsed stacks file not found.", path);
        }

        var length = new FileInfo(path).Length;
        if (length > effective.MaxFileBytes)
        {
            throw new ParseLimitExceededException(nameof(ParseLimits.MaxFileBytes), effective.MaxFileBytes, length);
        }

        return ParseCore(File.ReadLines(path), effective, out _, cancellationToken);
    }

    /// <summary>
    /// Parses collapsed stacks from an enumerable of lines.
    /// </summary>
    /// <param name="lines">Lines of text in Brendan Gregg collapsed stack format.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A FlameNode tree with "root" as the root node.</returns>
    public static FlameNode Parse(IEnumerable<string> lines, CancellationToken cancellationToken = default)
        => Parse(lines, out _, cancellationToken);

    /// <summary>
    /// Parses collapsed stacks from an enumerable of lines and reports how many lines were skipped.
    /// </summary>
    /// <param name="lines">Lines of text in Brendan Gregg collapsed stack format.</param>
    /// <param name="skippedLines">Receives the number of non-blank lines that were ignored because they had no frames,
    /// no count, or a count that was not a finite positive number. Blank lines are not counted. Zero when every line was used.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A FlameNode tree with "root" as the root node.</returns>
    public static FlameNode Parse(IEnumerable<string> lines, out int skippedLines, CancellationToken cancellationToken = default)
        => ParseCore(lines, limits: null, out skippedLines, cancellationToken);

    /// <summary>
    /// Builds the tree from <paramref name="lines"/>, applying the stack depth limit when <paramref name="limits"/> is not null.
    /// </summary>
    private static FlameNode ParseCore(
        IEnumerable<string> lines,
        ParseLimits? limits,
        out int skippedLines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var root = new FlameNode("root");
        skippedLines = 0;

        foreach (var line in lines)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(line))
            {
                continue; // Skip blank lines
            }

            if (!TryParseLine(line, out var frames, out var count))
            {
                skippedLines++;
                continue;
            }

            if (limits is not null && frames.Count > limits.MaxStackDepth)
            {
                throw new ParseLimitExceededException(nameof(ParseLimits.MaxStackDepth), limits.MaxStackDepth, frames.Count);
            }

            AddStack(root, frames, count);
        }

        return root;
    }

    /// <summary>
    /// Adds a stack to the tree, creating or reusing one node per frame and adding
    /// the count to every node on the path so each node's value is its subtree total.
    /// </summary>
    private static void AddStack(FlameNode root, List<string> frames, double count)
    {
        root.Value += count;

        var current = root;
        foreach (var frame in frames)
        {
            current = current.AddChild(frame);
            current.Value += count;
        }
    }

    /// <summary>
    /// Splits a line into its frames (outermost first) and its count.
    /// </summary>
    /// <returns><see langword="false"/> when the line has no count, a non-finite or non-positive count, or no frames.</returns>
    private static bool TryParseLine(string line, out List<string> frames, out double count)
    {
        frames = new List<string>();
        count = 0;

        // Split on the last whitespace to separate frames from the count
        var trimmed = line.TrimEnd();
        var separatorIndex = trimmed.LastIndexOfAny(CountSeparators);
        if (separatorIndex <= 0)
        {
            return false; // No count value
        }

        if (!double.TryParse(trimmed.AsSpan(separatorIndex + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out count) ||
            !double.IsFinite(count) || count <= 0)
        {
            return false; // Invalid, non-finite, or zero/negative count
        }

        foreach (var part in trimmed.AsSpan(0, separatorIndex).ToString().Split(FrameSeparator))
        {
            var frame = part.Trim();
            if (frame.Length > 0)
            {
                frames.Add(frame);
            }
        }

        return frames.Count > 0;
    }
}

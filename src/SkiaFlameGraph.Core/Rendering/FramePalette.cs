using System;
using System.Text.RegularExpressions;
using System.Threading;
using SkiaSharp;

namespace SkiaFlameGraph.Core.Rendering;

/// <summary>
/// Deterministic colouring for frames. The classic flame‑graph look uses warm
/// hues; the exact shade is derived from a hash of the frame name so the same
/// method always gets the same colour across renders, which makes visual diffs
/// between two profiles readable.
/// </summary>
public static class FramePalette
{
    /// <summary>Highlight colour for frames matching the highlight pattern.</summary>
    private const byte HighlightColorRed = 0xff;
    private const byte HighlightColorGreen = 0x6b;
    private const byte HighlightColorBlue = 0x35;
    /// <summary>Gets the colour used to highlight matching frames.</summary>
    public static SKColor HighlightColor { get; } = new(HighlightColorRed, HighlightColorGreen, HighlightColorBlue); // Vibrant orange

    /// <summary>Upper bound on a single highlight regex match, so hostile patterns cannot stall rendering.</summary>
    private static readonly TimeSpan HighlightMatchTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Single-entry cache of the most recently compiled highlight pattern.</summary>
    private static HighlightRegexEntry? _highlightCache;

    /// <summary>A compiled highlight pattern together with the source text it was built from.</summary>
    /// <param name="Pattern">The regular expression source text.</param>
    /// <param name="Regex">The compiled regex for <paramref name="Pattern"/>.</param>
    private sealed record HighlightRegexEntry(string Pattern, Regex Regex);

    /// <summary>
    /// Returns a deterministic colour for the given frame name.
    /// </summary>
    /// <param name="name">The name of the frame.</param>
    /// <returns>A colour derived from the frame name.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <c>null</c> or empty.</exception>
    public static SKColor ForFrame(string name)
    {
        ThrowIfNameInvalid(name);

        var hash = StableHash(name);

        // Hue band 8..45 degrees (reds → oranges → yellows).
        var hue = 8f + (hash % 37);
        var sat = 55f + ((hash >> 8) % 25);   // 55..80
        var light = 45f + ((hash >> 16) % 15); // 45..60

        return SKColor.FromHsl(hue, sat, light);
    }

    /// <summary>
    /// Gets the colour for a frame, using the highlight colour if the frame name matches the pattern.
    /// </summary>
    /// <param name="name">The frame name to check.</param>
    /// <param name="highlightPattern">
    /// The regex pattern to match against; <c>null</c> or empty means no highlighting. Each match attempt
    /// is limited to 100 ms; a pattern that times out on <paramref name="name"/> is treated as not matching.
    /// </param>
    /// <returns>The highlight colour on a match, otherwise the colour from <see cref="ForFrame(string)"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <c>null</c> or empty, or when <paramref name="highlightPattern"/> is not a valid regular expression.</exception>
    public static SKColor ForFrame(string name, string? highlightPattern)
    {
        ThrowIfNameInvalid(name);

        if (!string.IsNullOrEmpty(highlightPattern) && IsHighlighted(name, highlightPattern))
        {
            return HighlightColor;
        }

        return ForFrame(name);
    }

    /// <summary>
    /// Checks whether <paramref name="name"/> matches <paramref name="pattern"/> within the match timeout.
    /// </summary>
    /// <param name="name">The frame name to check.</param>
    /// <param name="pattern">A non-empty regular expression.</param>
    /// <returns><c>true</c> if the pattern matches; <c>false</c> if it does not match or the match timed out.</returns>
    private static bool IsHighlighted(string name, string pattern)
    {
        try
        {
            return GetHighlightRegex(pattern).IsMatch(name);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// Returns the compiled regex for <paramref name="pattern"/>, reusing the last one when the pattern is unchanged.
    /// </summary>
    /// <param name="pattern">A non-empty regular expression.</param>
    /// <returns>A culture-invariant regex with a <see cref="HighlightMatchTimeout"/> match timeout.</returns>
    private static Regex GetHighlightRegex(string pattern)
    {
        var cached = Volatile.Read(ref _highlightCache);
        if (cached is not null && cached.Pattern == pattern)
        {
            return cached.Regex;
        }

        var entry = new HighlightRegexEntry(pattern, new Regex(pattern, RegexOptions.CultureInvariant, HighlightMatchTimeout));
        Volatile.Write(ref _highlightCache, entry);
        return entry.Regex;
    }

    /// <summary>
    /// Rejects <c>null</c> and empty names with a plain <see cref="ArgumentException"/>. Unlike
    /// <c>ArgumentException.ThrowIfNullOrEmpty</c>, this never throws <see cref="ArgumentNullException"/>
    /// for <c>null</c>, which would be a derived type and fail exact-type checks.
    /// </summary>
    /// <param name="name">The frame name to check.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <c>null</c> or empty.</exception>
    private static void ThrowIfNameInvalid(string name)
    {
        if (string.IsNullOrEmpty(name))
            throw new ArgumentException("Frame name cannot be null or empty.", nameof(name));
    }

    /// <summary>
    /// FNV‑1a hash. We avoid <see cref="string.GetHashCode()"/> because it is
    /// randomised per‑process, and we want stable colours between runs.
    /// </summary>
    /// <param name="s">The string to hash.</param>
    /// <returns>A stable 32‑bit hash value.</returns>
    private static uint StableHash(string s)
    {
        const uint offset = 2166136261;
        const uint prime = 16777619;
        var hash = offset;
        foreach (var ch in s)
        {
            hash ^= ch;
            hash *= prime;
        }
        return hash;
    }
}

using SkiaFlameGraph.Core.Models;
using SkiaSharp;
using System;
using System.IO;

namespace SkiaFlameGraph.Core.Rendering;

/// <summary>
/// Renders a call tree as a flame graph, with each frame represented by a box whose
/// width is proportional to its total time and whose position reflects its call depth.
/// </summary>
public sealed class FlameGraphRenderer : BaseFlameNodeRenderer, IFlameGraphRenderer
{
    private static readonly SKColor RootBarColor = new(0x3a, 0x3a, 0x44);
    private const string ElidedFrameLabel = "[...]";
    private const float LabelHorizontalPadding = 6f;
    private const float LabelLeftInset = 3f;
    private const float LabelBaselineFactor = 0.35f;
    private const float StrokeWidth = 1f;
    private const string Ellipsis = "…";

    private readonly Dictionary<(string Text, int Width), string> _labelCache = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="FlameGraphRenderer"/> class.
    /// </summary>
    /// <param name="options">The render options to use. If null, a default RenderOptions is created.</param>
    public FlameGraphRenderer(RenderOptions? options = null)
        : base(options)
    {
    }

    /// <summary>
    /// Renders a call tree as a flame graph and saves it as a PNG file.
    /// </summary>
    /// <param name="root">The root node of the call tree to render.</param>
    /// <param name="path">The file path to save the rendered PNG image.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is null or empty.</exception>
    public override void RenderToPng(FlameNode root, string path)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentException.ThrowIfNullOrEmpty(path);

        base.RenderToPng(root, path);
    }

    /// <summary>
    /// Renders the call tree as a flame graph.
    /// </summary>
    /// <param name="root">The root node of the call tree to render.</param>
    /// <returns>An <see cref="SKImage"/> representing the rendered flame graph.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="root"/> is null.</exception>
    public override SKImage Render(FlameNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        VerifySkiaSharpEnvironment();
        _options.EnsureValid();
        _labelCache.Clear();

        var depth = root.MaxDepth();
        var rows = depth + 1;
        var height = (int)MathF.Ceiling(rows * _options.RowHeight + _options.Padding * 2);
        var plotWidth = _options.Width - _options.Padding * 2;

        var info = new SKImageInfo(_options.Width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(_options.Background);

        SKTypeface? loadedTypeface = null;
        if (!string.IsNullOrWhiteSpace(_options.FontFile) && File.Exists(_options.FontFile))
        {
            loadedTypeface = SKTypeface.FromFile(_options.FontFile);
        }
        else if (!string.IsNullOrWhiteSpace(_options.FontFamily))
        {
            loadedTypeface = SKTypeface.FromFamilyName(_options.FontFamily);
        }

        // SKTypeface.Default is shared process-wide, so only dispose a typeface this call created.
        using var ownedTypeface = ReferenceEquals(loadedTypeface, SKTypeface.Default) ? null : loadedTypeface;
        var typeface = loadedTypeface ?? SKTypeface.Default;

        using var font = new SKFont(typeface, _options.FontSize);
        using var stroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = StrokeWidth,
            Color = _options.Background,
        };
        using var textPaint = new SKPaint { IsAntialias = true, Color = _options.TextColor };

        var total = root.Value;
        if (total == 0) total = 1;

        DrawNode(canvas, root, _options.Padding, plotWidth, total, rows, font, stroke, textPaint);

        return surface.Snapshot();
    }

    private void DrawNode(
        SKCanvas canvas, FlameNode node, float x, float width, double total, int rows,
        SKFont font, SKPaint stroke, SKPaint textPaint)
    {
        if (width < _options.MinBoxWidth)
            return;

        var rect = GetRowRect(node.Depth, x, width, rows);

        // The synthetic root gets a flat bar; real frames get palette colours.
        var fillColor = node.Depth == 0
            ? RootBarColor
            : FramePalette.ForFrame(node.Name, _options.HighlightPattern);
        var fill = GetPaintForColor(fillColor);
        canvas.DrawRect(rect, fill);
        canvas.DrawRect(rect, stroke);

        if (width >= _options.MinLabelWidth)
            DrawLabel(canvas, node.Name, rect, font, textPaint);

        // Apply subtree culling: if the parent frame itself is below the threshold, skip rendering children entirely
        // and render a single aggregated elided sliver instead
        if (node.Children.Count > 0 && !_options.ShouldRenderSubtree(width))
        {
            // Render a single aggregated sliver representing all culled children, in the row where they would be drawn
            // (depth + 1). It is skipped when that row does not exist, so it never overlaps the parent's row.
            var childDepth = node.Depth + 1;
            if (childDepth < rows && _options.ShouldRenderFrame(width))
            {
                var rectElided = GetRowRect(childDepth, x, width, rows);
                var elidedFillColor = FramePalette.ForFrame(ElidedFrameLabel, _options.HighlightPattern);
                var elidedFill = GetPaintForColor(elidedFillColor);
                canvas.DrawRect(rectElided, elidedFill);
                canvas.DrawRect(rectElided, stroke);
            }
            return;
        }

        // Lay children left-to-right, each scaled to its share of the parent.
        // Clamp each child's width to ensure it doesn't exceed the parent's remaining width,
        // which prevents drawing past the parent's right edge when child weights exceed parent weight.
        var childX = x;
        var parentRightEdge = x + width;

        foreach (var child in node.Children)
        {
            var childWidth = (float)(child.Value / total * (_options.Width - _options.Padding * 2));
            // Clamp child width to parent's bounds to prevent overflow
            var clampedChildWidth = Math.Min(childWidth, parentRightEdge - childX);
            DrawNode(canvas, child, childX, clampedChildWidth, total, rows, font, stroke, textPaint);
            childX += clampedChildWidth;
        }
    }

    private SKRect GetRowRect(int depth, float x, float width, int rows)
    {
        var y = _options.Inverted
            ? _options.Padding + depth * _options.RowHeight
            : _options.Padding + (rows - 1 - depth) * _options.RowHeight;

        return new SKRect(x, y, x + width, y + _options.RowHeight - 1);
    }

    private void DrawLabel(SKCanvas canvas, string text, SKRect rect, SKFont font, SKPaint paint)
    {
        var padded = rect.Width - LabelHorizontalPadding;
        var display = Ellipsize(text, font, padded);
        if (display.Length == 0)
            return;

        var baseline = rect.MidY + _options.FontSize * LabelBaselineFactor;
        canvas.Save();
        canvas.ClipRect(rect);
        canvas.DrawText(display, rect.Left + LabelLeftInset, baseline, SKTextAlign.Left, font, paint);
        canvas.Restore();
    }

    private string Ellipsize(string text, SKFont font, float maxWidth)
    {
        var cacheKey = (text, (int)maxWidth);
        if (_labelCache.TryGetValue(cacheKey, out var cached))
            return cached;

        string result;
        if (maxWidth <= 0)
        {
            result = string.Empty;
        }
        else if (font.MeasureText(text) <= maxWidth)
        {
            result = text;
        }
        else
        {
            // Keep as many characters as fit, split between the start and the end of the name so that
            // both the namespace/prefix and the method/suffix stay visible; the middle is replaced by the ellipsis.
            var low = 1;
            var high = text.Length - 1;
            var bestKept = 0;

            while (low <= high)
            {
                var kept = low + (high - low) / 2;
                var head = (kept + 1) / 2;
                var tail = kept - head;
                var candidate = text[..head] + Ellipsis + text[(text.Length - tail)..];
                if (font.MeasureText(candidate) <= maxWidth)
                {
                    bestKept = kept;
                    low = kept + 1;
                }
                else
                {
                    high = kept - 1;
                }
            }

            result = bestKept > 0
                ? text[..((bestKept + 1) / 2)] + Ellipsis + text[(text.Length - bestKept / 2)..]
                : string.Empty;
        }

        _labelCache[cacheKey] = result;
        return result;
    }

    /// <summary>
    /// Verifies that SkiaSharp is properly initialized by attempting to create a 1x1 surface.
    /// Throws an informative exception if initialization fails.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when SkiaSharp fails to initialize.</exception>
    private void VerifySkiaSharpEnvironment()
    {
        try
        {
            var info = new SKImageInfo(1, 1);
            using var surface = SKSurface.Create(info);
            if (surface == null)
            {
                throw new InvalidOperationException("SkiaSharp failed to create a surface. Please install SkiaSharp.NativeAssets.Linux and ensure fontconfig is installed.");
            }
        }
        catch (Exception ex)
        {
            // Wrap any exception in a more informative error about SkiaSharp initialization
            throw new InvalidOperationException("SkiaSharp failed to initialize. Please install SkiaSharp.NativeAssets.Linux and ensure fontconfig is installed.", ex);
        }
    }
}

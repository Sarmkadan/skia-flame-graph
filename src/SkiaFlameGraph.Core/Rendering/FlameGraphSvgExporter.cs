using System.Globalization;
using System.Text;
using SkiaFlameGraph.Core.Models;
using SkiaSharp;

namespace SkiaFlameGraph.Core.Rendering;

/// <summary>
/// Exports flame graphs to SVG format using hand-written SVG generation.
/// Uses the same layout math as FlameGraphRenderer for consistency.
/// </summary>
public class FlameGraphSvgExporter
{
    private readonly RenderOptions _options;

    // SVG constants
    private const string SvgNamespace = "http://www.w3.org/2000/svg";
    private const string FrameStrokeColor = "#333";
    private const float FrameStrokeWidth = 0.5f;
    private const float FrameHoverStrokeWidth = 1f;
    private const string FrameHoverStrokeColor = "#000";
    private const string LabelFontFamily = "Arial, sans-serif";
    private const float LabelFontSize = 11f;
    private const string LabelFillColor = "#fff";
    private const string LabelTextShadow = "0 0 2px #000";
    private const float MinFrameWidth = 0.4f;
    private const int LabelMinWidthForDisplay = 28;
    private const int LabelMinHeightForDisplay = 12;
    private const int LabelPadding = 3;
    private const int LabelTruncationOffset = 6;
    private const string UnnamedFrameLabel = "unknown";

    /// <summary>
    /// Initializes a new instance of the <see cref="FlameGraphSvgExporter"/> class.
    /// </summary>
    /// <param name="options">The options that control SVG rendering.</param>
    public FlameGraphSvgExporter(RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
    }

    /// <summary>
    /// Renders the flame graph rooted at <paramref name="root"/> to an SVG file.
    /// </summary>
    /// <param name="root">The root node of the flame graph to render.</param>
    /// <param name="path">The path of the SVG file to write.</param>
    public void RenderToSvg(FlameNode root, string path)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Path cannot be null or empty", nameof(path));

        var svg = GenerateSvg(root);
        File.WriteAllText(path, svg);
    }

    private string GenerateSvg(FlameNode root)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">");

        // Calculate total value for scaling
        var totalValue = CalculateTotalValue(root);
        var width = _options.Width;
        var height = CalculateTotalHeight(root);

        sb.AppendLine(CultureInfo.InvariantCulture, $"<svg width=\"{width}\" height=\"{height}\" version=\"1.1\" xmlns=\"{SvgNamespace}\">");
        sb.AppendLine("  <style type=\"text/css\"><![CDATA[");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    .frame {{ stroke: {FrameStrokeColor}; stroke-width: {FrameStrokeWidth}; }}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    .frame:hover {{ stroke-width: {FrameHoverStrokeWidth}; stroke: {FrameHoverStrokeColor}; }}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"    .frame-label {{ font-family: {LabelFontFamily}; font-size: {LabelFontSize}px; fill: {LabelFillColor}; text-shadow: {LabelTextShadow}; }}");
        sb.AppendLine("  ]]></style>");

        // Draw frames recursively
        var y = 0f;
        DrawFramesRecursive(root, 0, 0, y, (float)totalValue, width, sb);

        sb.AppendLine("</svg>");
        return sb.ToString();
    }

    private double CalculateTotalValue(FlameNode node)
    {
        if (node.Children == null || node.Children.Count == 0)
            return node.Value;

        var total = node.Value;
        foreach (var child in node.Children)
        {
            total += CalculateTotalValue(child);
        }
        return total;
    }

    private int CalculateTotalHeight(FlameNode node)
    {
        if (node == null)
            return 0;

        var maxChildDepth = 0;
        foreach (var child in node.Children)
        {
            maxChildDepth = Math.Max(maxChildDepth, CalculateTotalHeight(child));
        }

        return (node.Depth + 1) * (int)_options.RowHeight;
    }

    private void DrawFramesRecursive(FlameNode node, int depth, float x, float y, float totalValue, int width, StringBuilder sb)
    {
        if (node == null || node.Value <= 0)
            return;

        // Calculate width proportional to node value
        var nodeWidth = (float)(node.Value / totalValue * width);

        // Ensure minimum width for visibility
        if (nodeWidth < MinFrameWidth)
            nodeWidth = MinFrameWidth;

        // Calculate height per depth level
        var rowHeight = _options.RowHeight;

        // Get color from palette
        var color = FramePalette.ForFrame(string.IsNullOrEmpty(node.Name) ? UnnamedFrameLabel : node.Name);

        // Draw rectangle
        var rectX = x;
        var rectY = y + depth * rowHeight;
        var rectWidth = nodeWidth;
        var rectHeight = rowHeight;

        sb.Append(CultureInfo.InvariantCulture, $"  <rect x=\"{rectX:F1}\" y=\"{rectY:F1}\" width=\"{rectWidth:F1}\" height=\"{rectHeight:F1}\" ");
        sb.Append(CultureInfo.InvariantCulture, $"fill=\"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}\" class=\"frame\" ");
        sb.AppendLine(CultureInfo.InvariantCulture, $"data-name=\"{EscapeXml(node.Name)}\" data-value=\"{node.Value}\"/>");

        // Draw label if there's enough space
        if (nodeWidth > LabelMinWidthForDisplay && rowHeight > LabelMinHeightForDisplay)
        {
            var labelX = rectX + LabelPadding;
            var labelY = rectY + (rowHeight / 2) + LabelPadding;
            var labelText = TruncateLabel(node.Name, (int)(nodeWidth - LabelTruncationOffset));

            sb.AppendLine(CultureInfo.InvariantCulture, $"  <text x=\"{labelX:F1}\" y=\"{labelY:F1}\" class=\"frame-label\">{EscapeXml(labelText)}</text>");
        }

        // Recursively draw children
        if (node.Children != null && node.Children.Count > 0)
        {
            var childX = x;
            foreach (var child in node.Children)
            {
                DrawFramesRecursive(child, depth + 1, childX, y, totalValue, width, sb);
                childX += (float)(child.Value / totalValue * width);
            }
        }
    }

    private string TruncateLabel(string label, int maxChars)
    {
        if (label.Length <= maxChars)
            return label;

        return label.Substring(0, maxChars - 3) + "...";
    }

    private string EscapeXml(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
    }
}

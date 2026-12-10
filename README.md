# SkiaFlameGraph

Renders flame graphs and treemaps from .NET profiler output using
[SkiaSharp](https://github.com/mono/SkiaSharp). Point it at a `speedscope` file
produced by `dotnet-trace` and it draws a PNG - no browser, no JavaScript, no
headless Chromium.

The intent is a small, embeddable library you can call from a CI step or a
dashboard service to turn a captured trace into an image artifact.

## Why

The usual way to look at a `.nettrace` is to convert it to speedscope and open
[speedscope.app](https://www.speedscope.app) in a browser. That is great
interactively, but it is awkward when you just want a picture attached to a CI
run, a regression report, or a Slack message. This produces that picture
directly from managed code.

## Layout

```
SkiaFlameGraph.sln
├── src/SkiaFlameGraph.Core        class library (parser + renderers)
│   ├── Models/                    speedscope DTOs + the FlameNode call tree
│   ├── Parsing/                   SpeedscopeParser (evented + sampled)
│   └── Rendering/                 FlameGraphRenderer, TreemapRenderer, palette
├── samples/SkiaFlameGraph.Sample  console app that renders a trace to PNG
│   └── sample-trace.speedscope.json
├── samples/GettingStarted         minimal collapsed stacks -> 1920x1080 PNG
└── tests/SkiaFlameGraph.Tests     xUnit tests for the parser
```

## Getting Started

Render a [collapsed stacks](#input-format-collapsed-stacks) file to a 1920x1080
PNG in a new console app.

```bash
dotnet new console -o FlameDemo
cd FlameDemo

# SkiaSharp is the graphics dependency (valid on any OS)
dotnet add package SkiaSharp --version 4.150.1

# headless Linux only: bundles the native library so no X stack is needed
dotnet add package SkiaSharp.NativeAssets.Linux.NoDependencies --version 4.150.1

# SkiaFlameGraph.Core is not published to NuGet, so reference it from a clone
dotnet add reference ../skia-flame-graph/src/SkiaFlameGraph.Core/SkiaFlameGraph.Core.csproj
```

Replace `Program.cs` with:

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;
using SkiaSharp;

// Usage: dotnet run -- <input.collapsed.txt> <output.png>
const int Width = 1920;
const int Height = 1080;

var inputPath = args.Length > 0 ? args[0] : "stacks.txt";
var outputPath = args.Length > 1 ? args[1] : "flame.png";

// 1. Load collapsed stacks ("frame1;frame2;frame3 123" per line) into a call tree.
var root = CollapsedStacksParser.ParseFile(inputPath);

// 2. Pick a row height so the full stack depth fits inside 1080 px.
var options = new RenderOptions { Width = Width };
var rows = root.MaxDepth() + 1;
options.RowHeight = (Height - 2 * options.Padding) / rows;

// 3. Render to an SKImage, then draw it onto a 1920x1080 SKBitmap.
using var renderer = new FlameGraphRenderer(options);
using var image = renderer.Render(root);
using var bitmap = new SKBitmap(Width, Height);
using (var canvas = new SKCanvas(bitmap))
{
    canvas.Clear(options.Background);
    canvas.DrawImage(image, 0, 0, new SKSamplingOptions());
}

// 4. Encode as PNG and save to disk.
using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
using var stream = File.Create(outputPath);
png.SaveTo(stream);

Console.WriteLine($"Wrote {Path.GetFullPath(outputPath)}");
```

Run it against a collapsed stacks file:

```bash
dotnet run -- stacks.txt flame.png
```

The same code lives in `samples/GettingStarted`, so you can run it from this
repo with `dotnet run --project samples/GettingStarted -- stacks.txt flame.png`.

### Input format (collapsed stacks)

Each line is one unique call stack followed by a sample count, separated by a
space or tab. Frames are separated by `;` and listed outermost (caller) first.
Blank lines, lines without a count, and lines with a zero or negative count are
skipped. Repeated stacks are merged. A sample file looks like this:

```text
main;ProcessRequest;ParseJson 42
main;ProcessRequest;RenderView;DrawHeader 17
main;Startup;LoadConfig 5
```

Tools that emit this format include Brendan Gregg's `stackcollapse` scripts.

Text labels need a system font. If they come out blank in a minimal container,
install a font package as described in [Native dependencies](#native-dependencies).

## Getting a trace

```bash
# capture
dotnet-trace collect --process-id <pid> --output app.nettrace

# convert to speedscope
dotnet-trace convert app.nettrace --format speedscope
# -> app.speedscope.json
```

Both profile shapes the converter can emit are handled:

- **evented** - a stream of open/close frame events (default from recent
  `dotnet-trace`). Elapsed time between events is attributed to the frame on top
  of the stack.
- **sampled** - stacks plus per-sample weights.

## Running the sample

```bash
# uses the bundled sample-trace.speedscope.json when no path is given
dotnet run --project samples/SkiaFlameGraph.Sample

# or against your own trace, writing PNGs into ./out
dotnet run --project samples/SkiaFlameGraph.Sample -- app.speedscope.json ./out
```

This writes `flame.png` and `treemap.png`.

## Using the library

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;

var root = SpeedscopeParser.ParseFile("app.speedscope.json");

var options = new RenderOptions { Width = 1920, Inverted = false };
new FlameGraphRenderer(options).RenderToPng(root, "flame.png");
new TreemapRenderer(options).RenderToPng(root, "treemap.png");
```

`Render(...)` returns an `SKImage` if you want to composite it yourself instead
of writing straight to disk.

### Untrusted input

Speedscope documents parsed through `SpeedscopeParser` are checked against
`ParseLimits` (file size, frame count, events/samples per profile and call-tree
depth) with the defaults documented in [docs/ParseLimits.md](docs/ParseLimits.md).
An input that exceeds a limit throws `ParseLimitExceededException`, which derives
from `FormatException`:

```csharp
var limits = new ParseLimits { MaxFileBytes = 64 * 1024 * 1024, MaxStackDepth = 512 };
var root = SpeedscopeParser.ParseFile(uploadPath, limits: limits);
```

`CollapsedStacksParser.ParseFile(path, limits)` applies `MaxFileBytes` and `MaxStackDepth` in the same way.

Before any bytes are read, `ProfileLoader.Validate` rejects a null or empty path,
a missing file, a non-`.json` extension (`NotSupportedException`) and a file over
`MaxFileBytes`. See [docs/ProfileLoader.md](docs/ProfileLoader.md).

Pass an `ILogger` (from `Microsoft.Extensions.Logging.Abstractions`) to `ParseFile` to get
an Information entry for each accepted file and each successful parse, and a Warning entry
for malformed input. Without a logger, nothing is logged:

```csharp
var root = SpeedscopeParser.ParseFile(path, logger: loggerFactory.CreateLogger<Program>());
```

## FlameGraphRenderer

The `FlameGraphRenderer` class is responsible for rendering a call tree as a flame graph using SkiaSharp.
It is located in `src/SkiaFlameGraph.Core/Rendering/FlameGraphRenderer.cs`.

Example usage:

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;

// Parse the speedscope file to get the root node of the call tree
var root = SpeedscopeParser.ParseFile("app.speedscope.json");

// Configure rendering options (optional)
var options = new RenderOptions { Width = 1920, Inverted = false };

// Create the renderer and render to PNG
new FlameGraphRenderer(options).RenderToPng(root, "flame.png");

// Alternatively, render to an SKImage for further processing
using var image = new FlameGraphRenderer(options).Render(root);
// Now you can use the image (e.g., save it in a different format, composite, etc.)
```

The renderer produces a flame graph where:
- The x-axis represents the total time (or weight) in the profile.
- The y-axis represents the call stack depth (root at the bottom unless `Inverted` is set to true).
- Each box corresponds to a function frame, with width proportional to the time spent in that function and its children.
- The color of each box is deterministic based on the function name (using FNV-1a hash) so the same function gets the same color across runs.

For more details on configuration, see the [RenderOptions](#renderoptions) section.

### Rendering notes

- Frame colours are deterministic - derived from an FNV-1a hash of the frame
  name - so the same method keeps the same shade between runs. That makes two
  side-by-side graphs comparable at a glance.
- Recursive / repeated frames are merged into a single wider box rather than a
  tower of one-pixel slivers.
- `RenderOptions.Inverted` flips the flame graph into an icicle (root on top).

## TreemapRenderer

`TreemapRenderer` draws the same call tree as a squarified treemap
(Bruls, Huizing, van Wijk 2000). Each frame's children are packed into its
rectangle with areas proportional to their time, so it is an alternative to the
flame graph when you care more about aggregate cost than call ordering. It lives
in `src/SkiaFlameGraph.Core/Rendering/TreemapRenderer.cs` and implements
`ITreemapRenderer`.

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;

var root = SpeedscopeParser.ParseFile("app.speedscope.json");

// Same RenderOptions as the flame graph; Width drives the default height
var options = new RenderOptions { Width = 1920 };

// Write straight to disk
new TreemapRenderer(options).RenderToPng(root, "treemap.png");

// Or get an SKImage to composite or re-encode yourself
using var image = new TreemapRenderer(options).Render(root);

// Or force a specific pixel height instead of the default
using var tall = new TreemapRenderer(options).Render(root, height: 1200);
```

Rendering notes:

- When no height is given, the image is 62% of `Width` tall.
- Children are sorted largest-first before packing, so the biggest cost blocks
  come first and are easiest to spot.
- Leaves, and any node deeper than 12 levels, are filled as single cells instead
  of being subdivided further.
- Labels are clipped to their cell and skipped when the cell is too small to
  show text.
- Colours come from the same deterministic `FramePalette` as the flame graph, so
  a function has the same colour in both views.
- `RenderOptions.Padding`, `Background`, `TextColor` and `FontSize` apply as they
  do for the flame graph. `Inverted` does not change the treemap layout.

See [docs/TreemapRenderer.md](docs/TreemapRenderer.md) for the full member list.

## Native dependencies

SkiaSharp needs its native library at runtime. The sample references
`SkiaSharp.NativeAssets.Linux.NoDependencies` so it runs on a headless server
without an X stack. On Windows/macOS the base `SkiaSharp` package already ships
the native bits. Text labels use the default system typeface; install a font
package (e.g. `fontconfig` + `ttf-dejavu`) if labels come out blank on a minimal
container.

## Status

Active. Parser and both renderers work end to end; the sample produces images.
Next up: per-thread profile selection, a search/highlight overlay, and SVG
output alongside PNG.

## RenderOptions

Configuration class that controls the appearance of flame graphs and treemaps. Set
public properties to change canvas size, spacing, colours, and minimum sizing
thresholds before rendering. All values are in pixels except colours which use
SkiaSharp's `SKColor`.

### Options

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Width` | `int` | `1600` | Width of the rendered flame graph, in pixels. |
| `RowHeight` | `float` | `22f` | Height of a single frame row, in pixels. |
| `MinLabelWidth` | `float` | `28f` | Frames narrower than this are drawn but not labelled. |
| `MinBoxWidth` | `float` | `0.4f` | Frames narrower than this are skipped entirely. |
| `MinSubtreeWidthPx` | `float` | `0.5f` | Subtrees whose scaled width falls below this threshold are culled entirely during layout. Set to 0 to disable subtree culling. |
| `Padding` | `float` | `16f` | Padding around the rendered flame graph, in pixels. |
| `FontSize` | `float` | `12f` | Font size used for frame labels, in pixels. |
| `Background` | `SKColor` | `new(0x1e, 0x1e, 0x24)` | Background color of the rendered flame graph (dark gray/blue). |
| `TextColor` | `SKColor` | `new(0xf0, 0xf0, 0xf0)` | Color used for frame label text (light gray). |
| `Inverted` | `bool` | `false` | Draw deepest frames at the top (icicle) instead of bottom (flame). |
| `HighlightPattern` | `string?` | `null` | Regex pattern for frame names to highlight. Frames matching this pattern will be drawn with a distinct highlight color. If null or empty, no frames are highlighted. |

Example usage:

```csharp
var options = new RenderOptions
{
    Width = 1920,
    RowHeight = 24f,
    MinLabelWidth = 32f,
    MinBoxWidth = 1f,
    Padding = 20f,
    FontSize = 14f,
    Background = new SKColor(0x28, 0x28, 0x2e),
    TextColor = new SKColor(0xff, 0xff, 0xff),
    Inverted = false
};
```

## Customizing colors

Frame colours come from `FramePalette`. Every frame gets a deterministic warm
hue derived from a hash of its name, so the same function keeps its colour
between renders. The colour settings you can change are `Background`,
`TextColor` and `HighlightPattern` on `RenderOptions`. There is no alternative
built-in palette and no per-frame colour callback, so frames cannot be coloured
by namespace directly.

The program below goes from loading a trace to PNG output. The same code is in
`samples/CustomColors`, which renders it against the bundled trace.

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;
using SkiaSharp;

// 1. Load the profile
var root = SpeedscopeParser.ParseFile("app.speedscope.json");

// 2. Default palette: each frame gets FramePalette.ForFrame(name)
new FlameGraphRenderer(new RenderOptions { Width = 1920 })
    .RenderToPng(root, "colors-default.png");

// 3. Dark theme: background and label colours; frame colours are unchanged
var dark = new RenderOptions
{
    Width = 1920,
    Background = new SKColor(0x10, 0x10, 0x14),
    TextColor = new SKColor(0xf5, 0xf5, 0xf5)
};
new FlameGraphRenderer(dark).RenderToPng(root, "colors-dark.png");

// 4. Highlight: matching frames are drawn in FramePalette.HighlightColor (#FF6B35)
var highlight = new RenderOptions
{
    Width = 1920,
    HighlightPattern = @"^(OrdersController|OrderService|PricingEngine)\."
};
new FlameGraphRenderer(highlight).RenderToPng(root, "colors-highlight.png");
```

Notes:

- `HighlightPattern` is matched with `Regex.IsMatch`, so anchor it with `^` to
  match name prefixes such as `^MyApp\.`.
- `FramePalette.HighlightColor` is read-only and orange, which is close to the
  default palette. Highlighted frames stand out less than you might expect.
- Giving `System.*` frames grey and `MyApp.*` frames orange needs a per-frame
  colour hook in `RenderOptions`, which does not exist yet.

## SpeedscopeFileExtensions

Provides a set of practical extension methods for analyzing, transforming, and querying speedscope profile data. These methods offer utilities for calculating metrics, retrieving frames, checking profile types, and identifying performance hotspots within your traces.

Example usage when analyzing profile data:

```csharp
using SkiaFlameGraph.Core.Models;
using System;

// Load a speedscope file
var speedscopeFile = SpeedscopeParser.ParseFile("app.speedscope.json");

// Calculate metrics about the trace
Console.WriteLine($"Total duration: {speedscopeFile.GetTotalDuration():F2}ms");
Console.WriteLine($"Total events: {speedscopeFile.GetTotalEventCount()}");
Console.WriteLine($"Unique frames: {speedscopeFile.GetUniqueFrameCount()}");
Console.WriteLine($"Average duration per event: {speedscopeFile.GetAverageDurationPerEvent():F2}ms");
Console.WriteLine($"Max profile duration: {speedscopeFile.GetMaxProfileDuration():F2}ms");

// Check profile types
Console.WriteLine($"Has evented profiles: {speedscopeFile.HasEventedProfiles()}");
Console.WriteLine($"Has sampled profiles: {speedscopeFile.HasSampledProfiles()}");

// Get all profile names
foreach (var profileName in speedscopeFile.GetProfileNames())
{
    Console.WriteLine($"Profile: {profileName}");
}

// Find the hottest frame (most time spent)
var hottestFrame = speedscopeFile.GetHottestFrame();
if (hottestFrame.HasValue)
{
    var (frameIndex, cumulativeTime) = hottestFrame.Value;
    var frame = speedscopeFile.GetFrame(frameIndex);
    Console.WriteLine($"Hottest frame: {frame?.Name ?? "Unknown"} ({cumulativeTime:F2}ms cumulative time)");
}

// Access individual frames
var mainFrame = speedscopeFile.GetFrame(0);
if (mainFrame != null)
{
    Console.WriteLine($"Frame 0: {mainFrame.Name} at {mainFrame.File}:{mainFrame.Line}");
}
```

## SpeedscopeFile

Represents the root object model for a speedscope file format, which is the standard JSON format produced by `dotnet-trace convert --format speedscope`. This class contains all the metadata and profile data needed to render flame graphs and treemaps.


The `SpeedscopeFile` class includes:
- **Schema**: Optional JSON schema reference
- **Shared**: Shared frame data across all profiles
- **Profiles**: List of profile data (evented or sampled)
- **Name**: Optional name for the trace
- **Exporter**: Optional exporter information


Example usage when working with the raw model directly:

```csharp
using System.Text.Json;
using SkiaFlameGraph.Core.Models;

// Load a speedscope file
var json = await File.ReadAllTextAsync("app.speedscope.json");
var speedscopeFile = JsonSerializer.Deserialize<SpeedscopeFile>(json);

// Access shared frame data
var frame = speedscopeFile.Shared.Frames[0];
Console.WriteLine($"Frame: {frame.Name}, File: {frame.File}, Line: {frame.Line}");

// Access profile data
foreach (var profile in speedscopeFile.Profiles)
{
    Console.WriteLine($"Profile: {profile.Name}, Type: {profile.Type}, Unit: {profile.Unit}");
    
    if (profile.Events != null)
    {
        // Evented profile - stream of open/close frame events
        foreach (var ev in profile.Events)
        {
            Console.WriteLine($"  Event at {ev.At}: {ev.Type} frame {ev.Frame}");
        }
    }
    else if (profile.Samples != null)
    {
        // Sampled profile - stacks with weights
        Console.WriteLine($"  First sample: [{string.Join(", ", profile.Samples[0])}]");
        if (profile.Weights != null)
        {
            Console.WriteLine($"  Weight: {profile.Weights[0]}");
        }
    }
}

// Create a minimal speedscope file programmatically
var newFile = new SpeedscopeFile
{
    Name = "My Application Trace",
    Exporter = "SkiaFlameGraph",
    Shared = new SharedData
    {
        Frames = new List<Frame>
        {
            new Frame { Name = "Main", File = "Program.cs", Line = 10 },
            new Frame { Name = "ProcessRequest", File = "ApiController.cs", Line = 45 }
        }
    },
    Profiles = new List<Profile>
    {
        new Profile
        {
            Type = "evented",
            Name = "CPU Profile",
            Unit = "milliseconds",
            StartValue = 0,
            EndValue = 1000,
            Events = new List<ProfileEvent>
            {
                new ProfileEvent { Type = "O", Frame = 0, At = 0 },
                new ProfileEvent { Type = "O", Frame = 1, At = 100 },
                new ProfileEvent { Type = "C", Frame = 1, At = 200 },
                new ProfileEvent { Type = "C", Frame = 0, At = 1000 }
            }
        }
    }
};

// Serialize back to JSON
var jsonOutput = JsonSerializer.Serialize(newFile, new JsonSerializerOptions { WriteIndented = true });
await File.WriteAllTextAsync("output.speedscope.json", jsonOutput);
```

## RenderOptionsExtensions

Provides extension methods for fluently configuring `RenderOptions` and performing
common calculations needed during rendering. These methods allow you to chain
configuration calls and compute layout dimensions based on your rendering requirements.

Example usage:

```csharp
using SkiaFlameGraph.Core.Rendering;

// Fluent configuration with extension methods
var options = new RenderOptions { Width = 1200, RowHeight = 20f }
    .WithWidth(1920)
    .WithRowHeight(24f)
    .WithBackground(new SKColor(0x28, 0x28, 0x2e));

// Calculate dimensions for rendering
int totalHeight = options.CalculateTotalHeight(45);
int contentWidth = options.CalculateContentWidth();

// Check rendering conditions
bool shouldLabel = options.ShouldLabelFrame(40f);
bool shouldRender = options.ShouldRenderFrame(2f);

// Get padding values
float[] padding2D = options.GetPadding();
float[] padding4D = options.GetPaddingAllSides();
```

## Hot Functions Report

`HotFunctionsReport` aggregates FlameNode self-time by frame identity (name, file and line) across the whole tree and produces a list of the hottest functions sorted by self-time, descending. `ToText()` renders that list as a table with self-time, total time and percentage of total self-time for each function.

`HotFunctionsReportExtensions` adds JSON helpers for any `IHotFunctionsReport`: `ToJson()` serializes the report, and `FromJson()` / `TryFromJson()` are the matching readers.

| Member | Meaning |
|--------|---------|
| `HotFunctionsReport(FlameNode root)` | Builds the report by walking `root` and summing `SelfValue` (self) and `Value` (total) per function. Throws `ArgumentNullException` for a null root. |
| `Functions` | `IReadOnlyList<HotFunction>` sorted by `Self`, descending. |
| `TotalSelfTime` | Sum of self-time across all functions. |
| `ToText(int topN = 10)` | Text table of the top N functions plus a total line. A non-positive `topN` lists every function. |
| `HotFunction` | Nested entry with `Name`, `File`, `Line`, `Self`, `Total` and `Percent`. |
| `ToJson(bool indented = false)` | Serializes the report's `Functions` and `TotalSelfTime` as camelCase JSON. |
| `FromJson(string json)` | Intended to deserialize a report; returns `null` for empty or whitespace input. See the note below. |
| `TryFromJson(string json, out IHotFunctionsReport? report)` | Intended to return `false` on invalid JSON; see the note below. |

Example usage:

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Reporting;

// Parse the trace and build the flame graph
var root = SpeedscopeParser.ParseFile("app.speedscope.json");

// Generate the hot functions report
var report = new HotFunctionsReport(root);

// Output the top 10 functions by self-time
Console.WriteLine(report.ToText(10));

// Output every function, then serialize the report as indented JSON
Console.WriteLine(report.ToText(0));
string json = report.ToJson(indented: true);
```

Sample `ToText(2)` output:

```
Hot Functions Report
===================

#   Name                          Self      Total     %
--  ----------------------------- --------- --------- --------
 1  a                                 6.00      6.00  60.00%
 2  root                              4.00     10.00  40.00%

Total: 10.00 units across 2 functions
```

The `Percent` of each `HotFunction` is calculated against the report's `TotalSelfTime`.

> **Note:** `FromJson()` and `TryFromJson()` do not currently round-trip. `HotFunctionsReport` has no
> parameterless or JSON-bindable constructor, so deserializing even valid JSON throws
> `InvalidOperationException`. `TryFromJson()` only catches `JsonException`, so it throws too instead of
> returning `false`. Use `ToJson()` for export only until this is fixed.

## Collapsed Stacks Exporter

`CollapsedStacksExporter` writes a `FlameNode` tree back out in the [collapsed stacks](#input-format-collapsed-stacks) format, so a tree built from a speedscope or Chrome trace can be saved as text for other tools. Each node with a positive `SelfValue` produces one line: its ancestor names joined with `;`, then a space and the self value formatted with the invariant culture. Nodes with a zero or negative self value produce no line, so their time shows up only through their descendants.

| Member | Meaning |
|--------|---------|
| `static void ExportToWriter(FlameNode root, TextWriter writer)` | Writes every stack line to `writer`. |
| `static void ExportToFile(FlameNode root, string path)` | Writes UTF-8 text to `path`, overwriting any existing file. |
| `void ExportToFile(FlameNode root, string filePath, string baseDirectory)` | Instance overload. Resolves `filePath` against `baseDirectory`, creates the directory if needed, and throws `ArgumentException` if the resolved path escapes `baseDirectory`. |
| `void Export(FlameNode root, TextWriter writer)` | Instance wrapper around `ExportToWriter`. |
| `string ExportToString(FlameNode root)` | Instance method that returns the collapsed stacks text. |

Frame names are sanitized so each line stays parseable: `;`, `\n`, `\r` and tab are replaced with `_`. Spaces are kept, because the parser reads the count after the last space. Values are written as plain numbers, so `2.5` stays `2.5`.

Example usage:

```csharp
using SkiaFlameGraph.Core.Parsing;
using SkiaFlameGraph.Core.Rendering;

var root = CollapsedStacksParser.ParseFile("stacks.txt");

// Write the tree to a file, overwriting it if it exists
CollapsedStacksExporter.ExportToFile(root, "stacks.out.txt");

// Or get the text in memory
string text = new CollapsedStacksExporter().ExportToString(root);
```

Given this input:

```text
main;ProcessRequest;ParseJson 42
main;Startup;My Func 2.5
```

the exporter writes:

```text
root;main;ProcessRequest;ParseJson 42
root;main;Startup;My Func 2.5
```

> **Note:** The export is not a lossless round trip yet. The parsers put every stack under a synthetic
> node named `root`, and the exporter writes that node as the first frame. Each line therefore starts with
> `root;`, and parsing the output again adds another `root;` to every stack. Remove the leading `root;`
> from each line if the output must match the original frames.

## FlameNode

`FlameNode` is the format-independent call-tree node that the flame graph, treemap and differential renderers all draw from. The parsers (`SpeedscopeParser`, `ChromeTraceParser`, `CollapsedStacksParser`) build a tree of these under a synthetic root at `Depth == 0`.

| Member | Meaning |
|---|---|
| `Name` | Frame name, set in the constructor and read-only. |
| `File`, `Line` | Source location when the profiler recorded one; `null` otherwise. |
| `Value` | Total weight of the subtree (self plus all descendants), in the profile's unit. |
| `SelfValue` | Computed: `Value` minus the sum of the children's `Value`, clamped at 0. |
| `Depth` | Distance from the synthetic root (root is 0). `AddChild` sets it to the parent's depth + 1. |
| `Children` | Child frames, in insertion order. |
| `Parent` | Parent node, or `null` for the root. |

`AddChild(name, file, line)` returns an existing child with the same name, file and line if there is one, so recursive calls collapse into a single wider box instead of a stack of slivers. Otherwise it creates the child, sets its `Depth` and `Parent`, and adds it. `AddChild` does not touch `Value`; the caller assigns weights.

`MaxDepth()` returns the number of levels below a node (0 for a leaf). It is relative to the node, so it does not depend on `Depth`.

Two nodes are equal when `Name`, `File`, `Line`, `Value`, `Depth` and `Parent` all match. `Children` are not compared.

Example usage when constructing a call tree programmatically:

```csharp
using SkiaFlameGraph.Core.Models;

// Create a root node for the main thread
var root = new FlameNode("Main") { File = "Program.cs", Line = 10, Value = 1000.0 };

// Add child frames, then assign their weights
var processRequest = root.AddChild("ProcessRequest", "ApiController.cs", 45);
processRequest.Value = 800.0;

var dbQuery = processRequest.AddChild("QueryDatabase", "UserRepository.cs", 120);
dbQuery.Value = 600.0;

var renderView = processRequest.AddChild("RenderView", "HomeController.cs", 50);
renderView.Value = 200.0;

// Add another branch
var apiCall = root.AddChild("ExternalApiCall", "HttpClient.cs", 200);
apiCall.Value = 150.0;

// Calculate metrics
Console.WriteLine($"Total tree depth: {root.MaxDepth()}");
Console.WriteLine($"Self value of ProcessRequest: {processRequest.SelfValue:F2}");

// Traverse the direct children
foreach (var child in root.Children)
{
    Console.WriteLine($"Frame: {child.Name}, Value: {child.Value:F2}, Depth: {child.Depth}");
}
```

## FlameNodeBuilder

Provides a fluent builder for constructing `FlameNode` instances with only the properties you need.

Example usage:

```csharp
using SkiaFlameGraph.Core.Models;

var node = new FlameNodeBuilder()
    .WithName("ProcessRequest")
    .WithFile("ApiController.cs")
    .WithLine(45)
    .WithValue(800.0)
    .WithDepth(1)
    .Build();
```

## FlameNodeExtensions

Provides utility methods for querying and analyzing the flame graph node tree structure. These methods allow you to search for specific nodes, calculate metrics, traverse the tree, and extract information about the call stack hierarchy.

Example usage when analyzing call stacks:

```csharp
using SkiaFlameGraph.Core.Models;
using System;
using System.Linq;

// Parse a speedscope file to get the flame graph root node
var root = SpeedscopeParser.ParseFile("app.speedscope.json");

// Find a specific node by name in the call tree
var mainNode = root.FindByName("Main");
if (mainNode != null)
{
    Console.WriteLine($"Found Main node with value: {mainNode.Value}");
}

// Get all nodes at a specific depth level (0 = root)
var nodesAtDepth2 = root.GetNodesAtDepth(2);
Console.WriteLine($"Nodes at depth 2: {nodesAtDepth2.Count()}");

// Calculate the sum of values for nodes matching a condition
var totalLibraryTime = root.SumValuesWhere(node => node.Name.Contains("Library"));
Console.WriteLine($"Total time in library code: {totalLibraryTime:F2}ms");

// Get all leaf nodes (nodes without children)
var leafNodes = root.GetLeafNodes();
Console.WriteLine($"Leaf nodes count: {leafNodes.Count()}");

// Calculate what percentage a specific node contributes to the total
var mainPercentage = root.CalculatePercentageOfTotal(mainNode);
Console.WriteLine($"Main contributes {mainPercentage:P2} of total time");

// Get the path from root to a specific node
var pathToNode = root.GetPathToNode(mainNode);
Console.WriteLine($"Path to Main: {string.Join(" → ", pathToNode)}");

// Find the deepest node in the tree
var deepestNode = root.GetDeepestNode();
Console.WriteLine($"Deepest node: {deepestNode.Name} at depth {deepestNode.GetDepth()}");

// Calculate cumulative value from a node up to the root
var cumulativeValue = mainNode.GetCumulativeValueToRoot();
Console.WriteLine($"Cumulative value to root: {cumulativeValue:F2}ms");

// Get the value of a node
var nodeValue = mainNode.Value;
Console.WriteLine($"Node value: {nodeValue:F2}ms");
```

## FlameGraphSvgExporterTests

xUnit test suite covering the `FlameGraphSvgExporter` class, which converts flame graph data to SVG format. These tests verify argument null handling, proper XML structure including declaration and doctype, correct visual elements (rect and text elements), special character escaping, and proper handling of edge cases like empty/negative values and deep trees.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify SVG exporter behaviour
var tests = new FlameGraphSvgExporterTests();

// Argument validation
tests.RenderToSvg_WithNullRoot_ThrowsArgumentNullException();
tests.RenderToSvg_WithEmptyPath_ThrowsArgumentException();
tests.RenderToSvg_WithNullOptions_ThrowsArgumentNullException();

// Basic SVG structure
tests.RenderToSvg_EmptyTree_ProducesValidSvgFile();
tests.RenderToSvg_SingleFrame_ContainsRectElement();
tests.RenderToSvg_SingleFrame_ContainsXmlDeclarationAndDoctype();
tests.RenderToSvg_SingleFrame_ContainsStyleSection();

// Visual elements and styling
tests.RenderToSvg_SpecialCharactersInFrameName_AreXmlEscaped();
tests.RenderToSvg_MultipleFrames_ContainsMultipleRectElements();
tests.RenderToSvg_FrameWithLabel_ContainsTextElement();
tests.RenderToSvg_FrameTooNarrow_LabelNotRendered();
tests.RenderToSvg_DeepTree_CalculatesCorrectHeight();
tests.RenderToSvg_FrameWithZeroValue_NotRendered();
tests.RenderToSvg_FrameWithNegativeValue_NotRendered();

// Output verification
tests.RenderToSvg_OutputsFileWithCorrectContent();
tests.RenderToSvg_ComplexTree_ContainsCorrectStructure();
tests.RenderToSvg_EmptyFrameName_HandledGracefully();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.FlameGraphSvgExporterTests"
```

## FlameNodeTests

xUnit test suite covering `FlameNode`, the aggregated call-tree node used by both the flame graph and treemap renderers. These tests pin down `AddChild` semantics - children land at the correct depth, identically named siblings stay distinct nodes unless they share file and line, in which case they are merged, and source file/line metadata is carried onto the child - as well as `MaxDepth` for both a lone leaf node and a three-level tree.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify FlameNode behaviour
var tests = new FlameNodeTests();

// AddChild builds the call tree correctly
tests.AddChild_CreatesChildWithCorrectDepth();
tests.AddChild_WithSameName_CreatesDistinctNodes();
tests.AddChild_WithFileAndLine_SetsMetadata();

// MaxDepth measures tree height
tests.MaxDepth_LeafNode_ReturnsZero();
tests.MaxDepth_ThreeLevelTree_ReturnsTwo();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.FlameNodeTests"
```

## ChromeTraceParserTests

xUnit test suite covering `ChromeTraceParser`, which turns Chrome Trace event JSON (`traceEvents`) into the aggregated call tree consumed by the renderers. These tests pin down how complete ("X") events and nested begin/end ("B"/"E") events become frames - including source file/line metadata, per-thread grouping via `tid`, and ordering by timestamp - and how malformed input behaves: events without a `tid` or without a matching close are ignored or skipped, while an empty events array or null deserialization throws.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify Chrome Trace parsing behaviour
var tests = new ChromeTraceParserTests();

// Complete ("X") events
tests.SimpleCompleteEvents_AreParsedCorrectly();
tests.CompleteEvents_WithFileAndLine_AreParsedCorrectly();

// Nested begin/end ("B"/"E") events, threads and ordering
tests.NestedBeginEndEvents_BuildProperCallTree();
tests.MultipleThreads_AreGroupedCorrectly();
tests.Events_AreSortedByTimestamp();

// Malformed / ignorable input
tests.EventsWithoutTid_AreIgnored();
tests.NonCompleteBeginEndEvents_AreSkipped();
tests.EmptyEventsArray_Throws();
tests.NullDeserialization_Throws();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.ChromeTraceParserTests"
```

## TreemapRendererJsonExtensionsTests

xUnit test suite covering the JSON serialization and deserialization extensions for `TreemapRenderer`. These tests verify argument null handling, compact JSON output, and proper exception throwing for invalid or empty JSON input.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;
var tests = new TreemapRendererJsonExtensionsTests();
tests.ToJson_NullValue_ThrowsArgumentNullException();
tests.ToJson_IndentsFalse_ReturnsCompactJson();
tests.FromJson_NullJson_ThrowsArgumentNullException();
tests.FromJson_EmptyOrWhitespaceJson_ThrowsJsonException();
tests.TryFromJson_NullJson_ThrowsArgumentNullException();
tests.TryFromJson_InvalidJson_ThrowsJsonException();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.TreemapRendererJsonExtensionsTests"
```

## FlameGraphRendererJsonExtensionsTests

xUnit test suite covering the JSON serialization and deserialization extensions for `FlameGraphRenderer`. These tests verify argument null handling, compact vs pretty JSON output, and proper exception throwing for invalid or empty JSON input.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;
using SkiaFlameGraph.Core.Rendering;
using System.Text.Json;

// Create a renderer instance
var renderer = new FlameGraphRenderer();

// Serialize to compact JSON (no indentation)
string compactJson = renderer.ToJson(indented: false);
// Serialize to pretty-printed JSON (with indentation)
string prettyJson = renderer.ToJson(indented: true);

// Deserialize from JSON
FlameGraphRenderer deserialized = FlameGraphRendererJsonExtensions.FromJson(prettyJson);

// Safe parsing that returns success/failure
bool success = FlameGraphRendererJsonExtensions.TryFromJson(compactJson, out FlameGraphRenderer parsedRenderer);
if (success && parsedRenderer != null)
{
    // Use the parsed renderer
    string roundTrip = parsedRenderer.ToJson();
}
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.FlameGraphRendererJsonExtensionsTests"
```

## TreemapRendererTests

xUnit test suite covering the `TreemapRenderer` class, which renders flame graph data as treemaps using SkiaSharp. These tests verify constructor behavior, rendering with various inputs (null, empty, single node, trees), depth guard protection, custom height parameters, PNG output functionality, and option-dependent output variations.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify TreemapRenderer behaviour
var tests = new TreemapRendererTests();

// Constructor behavior
tests.Constructor_WithNullOptions_UsesDefaultOptions();
tests.Constructor_WithValidOptions_UsesProvidedOptions();

// Rendering with various inputs
tests.Render_WithNullRoot_ThrowsArgumentNullException();
tests.Render_WithEmptyRoot_ReturnsValidImage();
tests.Render_WithSingleNode_ReturnsImageWithCorrectDimensions();
tests.Render_WithTreeWithChildren_ReturnsValidImage();
tests.Render_WithDeepTree_DepthGuardPreventsStackOverflow();
tests.Render_WithZeroWidthNode_DoesNotThrow();
tests.Render_WithCustomHeightParameter_ReturnsImageWithCustomHeight();

// PNG output functionality
tests.RenderToPng_WithNullRoot_ThrowsArgumentNullException();
tests.RenderToPng_WithNullPath_ThrowsArgumentNullException();
tests.RenderToPng_WithEmptyPath_ThrowsArgumentException();
tests.RenderToPng_WithValidInput_CreatesPngFile();
tests.RenderToPng_WithCustomHeight_CreatesPngWithCorrectDimensions();

// Additional rendering tests
tests.Render_WithLargeTree_ReturnsValidImage();
tests.Render_WithDifferentOptions_ProducesDifferentOutput();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.TreemapRendererTests"
```

## SpeedscopeFileTests

xUnit test suite covering the `SpeedscopeFile` class, which represents the root object model for the speedscope file format. These tests verify correct deserialization from JSON, property getters and setters for Schema, Name, and Exporter, initialization of Shared and Profiles collections, and frame property behaviors including nullability of File, Line, and Col fields.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;
var tests = new SpeedscopeFileTests();
tests.Deserialize_WithValidJson_ReturnsPopulatedFile();
tests.Deserialize_WithMinimalJson_ReturnsValidFile();
tests.Schema_GetAndSet_ReturnsExpectedValue();
tests.Schema_SetToNull_ReturnsNull();
tests.Name_GetAndSet_ReturnsExpectedValue();
tests.Name_SetToNull_ReturnsNull();
tests.Exporter_GetAndSet_ReturnsExpectedValue();
tests.Exporter_SetToNull_ReturnsNull();
tests.Shared_Get_ReturnsInitializedInstance();
tests.Shared_Set_ReplacesInstance();
tests.Profiles_Get_ReturnsInitializedList();
tests.Profiles_AddItems_ListContainsItems();
tests.Profiles_Clear_ListIsEmpty();
tests.Shared_Frames_Get_ReturnsInitializedList();
tests.Shared_Frames_AddItems_ListContainsItems();
tests.Frame_Name_Get_ReturnsEmptyStringByDefault();
tests.Frame_Name_Set_ReturnsExpectedValue();
tests.Frame_File_CanBeNull();
tests.Frame_Line_CanBeNull();
tests.Frame_Col_CanBeNull();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.SpeedscopeFileTests"
```

## SpeedscopeFileJsonExtensionsTests

xUnit test suite covering the JSON serialization and deserialization extensions for `SpeedscopeFile`. These tests verify that `ToJson` produces valid JSON strings with proper formatting and camelCase property names, that `FromJson` correctly deserializes valid JSON and handles edge cases like null or invalid input, and that `TryFromJson` provides a safe parsing alternative that returns success/failure status without throwing exceptions.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;
var tests = new SpeedscopeFileJsonExtensionsTests();
tests.ToJson_WithValidSpeedscopeFile_ReturnsJsonString();
tests.ToJson_WithIndentedTrue_ReturnsFormattedJson();
tests.ToJson_WithNullValue_ThrowsArgumentNullException();
tests.FromJson_WithValidJson_ReturnsSpeedscopeFile();
tests.FromJson_WithNullJson_ThrowsArgumentNullException();
tests.FromJson_WithInvalidJson_ThrowsJsonException();
tests.FromJson_WithEmptyJson_ReturnsSpeedscopeFileWithDefaults();
tests.TryFromJson_WithValidJson_ReturnsTrueAndDeserializes();
tests.TryFromJson_WithInvalidJson_ReturnsFalseAndNull();
tests.TryFromJson_WithNullJson_ThrowsArgumentNullException();
tests.RoundtripSerialization_ProducesEquivalentObject();
tests.RoundtripSerialization_WithTryFromJson_ProducesEquivalentObject();
tests.ToJson_ProducesCamelCasePropertyNames();
tests.FromJson_WithMinimalValidJson_ReturnsSpeedscopeFile();
tests.TryFromJson_WithEmptyObject_ReturnsTrueWithEmptyFile();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.SpeedscopeFileJsonExtensionsTests"
```

## CollapsedStacksParserTests

xUnit test suite covering the `CollapsedStacksParser` class, which parses collapsed-stack text lines into a flame node tree. These tests verify normal input builds correct tree, empty input returns empty root, malformed lines are skipped, duplicate stacks are merged, and whitespace handling ignores extra spaces.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify CollapsedStacksParser behaviour
var tests = new CollapsedStacksParserTests();

// Normal input builds correct tree
tests.Parse_NormalInput_BuildsCorrectTree();
// Empty input returns empty root
tests.Parse_EmptyInput_ReturnsEmptyRoot();
// Malformed lines are skipped
tests.Parse_MalformedLines_AreSkipped();
// Duplicate stacks merged correctly
tests.Parse_DuplicateStacks_MergedCorrectly();
// Whitespace handling ignores extra spaces
tests.Parse_WhitespaceHandling_IgnoresExtraSpaces();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.CollapsedStacksParserTests"
```

## FlameGraphRendererTests

xUnit test suite covering the `FlameGraphRenderer` class, which renders flame graph data using SkiaSharp. These tests verify constructor behavior, rendering with various inputs (null, empty, single node, trees), option handling (inverted, highlight pattern, custom background, custom dimensions), and PNG output functionality.

Example usage when exercising the suite programmatically:

```csharp
using SkiaFlameGraph.Tests;

// Instantiate the test suite and verify FlameGraphRenderer behaviour
var tests = new FlameGraphRendererTests();

// Constructor behavior
tests.Constructor_WithNullOptions_UsesDefaultOptions();
tests.Constructor_WithValidOptions_UsesProvidedOptions();
tests.Constructor_WithInvalidOptions_ThrowsValidationException();

// Rendering with various inputs
tests.Render_WithNullRoot_ThrowsArgumentNullException();
tests.Render_WithSingleNode_CalculatesCorrectHeight();
tests.Render_WithDeepTree_CalculatesCorrectHeight();

// PNG output functionality
tests.RenderToPng_WithNullRoot_ThrowsArgumentNullException();
tests.RenderToPng_WithNullPath_ThrowsArgumentNullException();
tests.RenderToPng_WithEmptyPath_ThrowsArgumentException();

// Option-dependent rendering
tests.Render_WithInvertedOption_CalculatesCorrectHeight();
tests.Render_WithHighlightPattern_CreatesRendererWithHighlightPattern();
tests.Render_WithCustomBackgroundColor_CreatesRendererWithCustomColor();
tests.Render_WithCustomDimensions_CreatesRendererWithCustomWidth();
```

Or run just this suite from the CLI:

```bash
dotnet test --filter "FullyQualifiedName~SkiaFlameGraph.Tests.FlameGraphRendererTests"
```

## FlameDiff

`FlameDiff` compares a baseline flame tree with a current flame tree and returns a
new `FlameNode` tree whose values represent the change between the profiles. A
positive value means the current profile spent more time or weight in that frame;
a negative value means it spent less. Child frames are matched by name.

The public API consists of one static method:

```csharp
public static FlameNode Diff(FlameNode baseline, FlameNode current)
```

Both arguments are required; passing `null` throws `ArgumentNullException`. The
input trees are not modified.

Example usage:

```csharp
using SkiaFlameGraph.Core;
using SkiaFlameGraph.Core.Models;

var baseline = new FlameNode("root") { Value = 100 };
baseline.AddChild("Parse").Value = 40;

var current = new FlameNode("root") { Value = 125 };
current.AddChild("Parse").Value = 55;
current.AddChild("Render").Value = 20;

var delta = FlameDiff.Diff(baseline, current);

Console.WriteLine(delta.Value);                       // 25
Console.WriteLine(delta.Children[0].Value);           // 15 (Parse)
Console.WriteLine(delta.Children[1].Value);           // 20 (Render)
```
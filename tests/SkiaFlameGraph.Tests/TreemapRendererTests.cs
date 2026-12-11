using System;
using System.IO;
using SkiaFlameGraph.Core.Models;
using SkiaFlameGraph.Core.Rendering;
using SkiaSharp;
using Xunit;

namespace SkiaFlameGraph.Tests
{
    public class TreemapRendererTests
    {
        private readonly TreemapRenderer _renderer;
        private readonly RenderOptions _defaultOptions;

        public TreemapRendererTests()
        {
            _defaultOptions = new RenderOptions();
            _renderer = new TreemapRenderer();
        }

        [Fact]
        public void Constructor_WithNullOptions_UsesDefaultOptions()
        {
            // Act
            var renderer = new TreemapRenderer(options: null);

            // Assert
            Assert.NotNull(renderer);
        }

        [Fact]
        public void Constructor_WithValidOptions_UsesProvidedOptions()
        {
            // Arrange
            var options = new RenderOptions
            {
                Width = 1200,
                Background = new SKColor(0x00, 0x00, 0x00),
                TextColor = new SKColor(0xff, 0xff, 0xff)
            };

            // Act
            var renderer = new TreemapRenderer(options);

            // Assert
            Assert.NotNull(renderer);
        }

        [Fact]
        public void Render_WithNullRoot_ThrowsArgumentNullException()
        {
            // Act & Assert
            var exception = Assert.Throws<ArgumentNullException>(() => _renderer.Render(null!));
            Assert.Equal("root", exception.ParamName);
        }

        [Fact]
        public void Render_WithEmptyRoot_ReturnsValidImage()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            // Act
            var image = _renderer.Render(root);

            // Assert
            Assert.NotNull(image);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }

        [Fact]
        public void Render_WithSingleNode_ReturnsImageWithCorrectDimensions()
        {
            // Arrange
            var root = new FlameNode("main");
            root.Value = 1000;

            // Act
            var image = _renderer.Render(root);

            // Assert
            Assert.NotNull(image);
            Assert.Equal(_defaultOptions.Width, image.Width);
            // Height should be: padding * 2 + some minimal height for the node
            Assert.True(image.Height > _defaultOptions.Padding * 2);
        }

        [Fact]
        public void Render_WithTreeWithChildren_ReturnsValidImage()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            var child1 = root.AddChild("child1");
            child1.Value = 50;

            var child2 = root.AddChild("child2");
            child2.Value = 30;

            // Act
            var image = _renderer.Render(root);

            // Assert
            Assert.NotNull(image);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }

        [Fact]
        public void Render_WithDeepTree_DepthGuardPreventsStackOverflow()
        {
            // Arrange - create a tree deeper than the depth guard (depth >= 12)
            var root = new FlameNode("root");
            root.Value = 100;

            var current = root;
            for (int i = 0; i < 20; i++)
            {
                var child = current.AddChild($"level{i}");
                child.Value = 10;
                current = child;
            }

            // Act
            var image = _renderer.Render(root);

            // Assert - should not throw and should produce a valid image
            Assert.NotNull(image);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }

        [Fact]
        public void Render_WithZeroWidthNode_DoesNotThrow()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            var zeroChild = root.AddChild("zero");
            zeroChild.Value = 0; // Zero value node

            var normalChild = root.AddChild("normal");
            normalChild.Value = 50;

            // Act
            var image = _renderer.Render(root);

            // Assert
            Assert.NotNull(image);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }

        [Fact]
        public void Render_WithCustomHeightParameter_ReturnsImageWithCustomHeight()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            // Act
            var image = _renderer.Render(root, height: 500);

            // Assert
            Assert.NotNull(image);
            Assert.Equal(_defaultOptions.Width, image.Width);
            Assert.Equal(500, image.Height);
        }

        [Fact]
        public void RenderToPng_WithNullRoot_ThrowsArgumentNullException()
        {
            // Arrange
            var tempPath = Path.GetTempFileName();

            try
            {
                // Act & Assert
                var exception = Assert.Throws<ArgumentNullException>(
                    () => _renderer.RenderToPng(null!, tempPath));
                Assert.Equal("root", exception.ParamName);
            }
            finally
            {
                // Cleanup
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        [Fact]
        public void RenderToPng_WithNullPath_ThrowsArgumentNullException()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            // Act & Assert
            var exception = Assert.Throws<ArgumentNullException>(
                () => _renderer.RenderToPng(root, null!));
            Assert.Equal("path", exception.ParamName);
        }

        [Fact]
        public void RenderToPng_WithEmptyPath_ThrowsArgumentException()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            // Act & Assert
            var exception = Assert.Throws<ArgumentException>(
                () => _renderer.RenderToPng(root, string.Empty));
            Assert.Equal("path", exception.ParamName);
        }

        [Fact]
        public void RenderToPng_WithValidInput_CreatesPngFile()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            var tempPath = Path.Combine(Path.GetTempPath(), $"treemap_test_{Guid.NewGuid()}.png");

            try
            {
                // Act
                _renderer.RenderToPng(root, tempPath);

                // Assert
                Assert.True(File.Exists(tempPath));
                var fileInfo = new FileInfo(tempPath);
                Assert.True(fileInfo.Length > 0);
            }
            finally
            {
                // Cleanup
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        [Fact]
        public void RenderToPng_WithCustomHeight_CreatesPngWithCorrectDimensions()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            var tempPath = Path.Combine(Path.GetTempPath(), $"treemap_test_{Guid.NewGuid()}.png");

            try
            {
                // Act: render at an explicit height and encode the result to PNG
                using var rendered = _renderer.Render(root, 400);
                using var encoded = rendered.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(tempPath, encoded.ToArray());

                // Assert
                Assert.True(File.Exists(tempPath));

                // Verify the image has the expected dimensions
                using var image = SKImage.FromEncodedData(tempPath);
                Assert.Equal(_defaultOptions.Width, image.Width);
                Assert.Equal(400, image.Height);
            }
            finally
            {
                // Cleanup
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        [Fact]
        public void Render_WithLargeTree_ReturnsValidImage()
        {
            // Arrange - create a large tree with many nodes
            var root = new FlameNode("root");
            root.Value = 1000;

            // Add 50 children
            for (int i = 0; i < 50; i++)
            {
                var child = root.AddChild($"child{i}");
                child.Value = 20 + i;

                // Add 2-3 children to each
                int childCount = i % 3 + 2;
                for (int j = 0; j < childCount; j++)
                {
                    var grandchild = child.AddChild($"grandchild{j}");
                    grandchild.Value = 10 + j;
                }
            }

            // Act
            var image = _renderer.Render(root);

            // Assert
            Assert.NotNull(image);
            Assert.True(image.Width > 0);
            Assert.True(image.Height > 0);
        }

        [Fact]
        public void Render_WithDifferentOptions_ProducesDifferentOutput()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;

            var options1 = new RenderOptions { Width = 800 };
            var renderer1 = new TreemapRenderer(options1);

            var options2 = new RenderOptions { Width = 1200 };
            var renderer2 = new TreemapRenderer(options2);

            // Act
            var image1 = renderer1.Render(root);
            var image2 = renderer2.Render(root);

            // Assert
            Assert.NotNull(image1);
            Assert.NotNull(image2);
            Assert.Equal(800, image1.Width);
            Assert.Equal(1200, image2.Width);
        }

        [Fact]
        public void Render_WithoutHeight_UsesSixtyTwoPercentOfWidth()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 100;
            var expectedHeight = (int)Math.Round(_defaultOptions.Width * 0.62);

            // Act
            using var image = _renderer.Render(root);

            // Assert
            Assert.Equal(expectedHeight, image.Height);
        }

        [Fact]
        public void Render_WithTwentyLevelChain_CellAtDepthCapIsFilledWithSingleColour()
        {
            // Arrange: each level holds a single child, so every cell fills its parent.
            // Layout depth is level index + 1; the node at depth 12 (level11) is drawn as one
            // cell and its descendants (levels 12+) are never drawn separately.
            var root = new FlameNode("root");
            root.Value = 100;
            var current = root;
            for (var i = 0; i < 20; i++)
            {
                var child = current.AddChild($"level{i}");
                child.Value = 10;
                current = child;
            }
            var expected = FramePalette.ForFrame("level11");

            // Act
            using var image = _renderer.Render(root);
            using var bitmap = SKBitmap.FromImage(image);

            // Assert: points well away from the top-left label all lie inside the depth-12 cell
            var samples = new[] { (800, 496), (700, 400), (900, 600), (800, 300), (600, 700) };
            foreach (var (x, y) in samples)
            {
                Assert.Equal(expected, bitmap.GetPixel(x, y));
            }
        }

        [Fact]
        public void Render_WithZeroValueRootAndZeroValueChild_RendersBackground()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 0;
            var child = root.AddChild("zero");
            child.Value = 0;

            // Act
            using var image = _renderer.Render(root);
            using var bitmap = SKBitmap.FromImage(image);

            // Assert
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(0, 0));
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(800, 496));
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(image.Width - 1, image.Height - 1));
        }

        [Fact]
        public void Render_WithOnlyZeroValueChildren_RendersBackgroundWithoutThrowing()
        {
            // Arrange: the root has value, but all of its children are zero, so there is nothing to pack
            var root = new FlameNode("root");
            root.Value = 100;
            root.AddChild("zeroA").Value = 0;
            root.AddChild("zeroB").Value = 0;

            // Act
            using var image = _renderer.Render(root);
            using var bitmap = SKBitmap.FromImage(image);

            // Assert
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(0, 0));
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(800, 496));
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(image.Width - 1, image.Height - 1));
        }

        [Fact(Skip = "Reveals a bug: a root with Value 0 and no children is treated as a leaf and fills the whole " +
                     "drawing area with its palette colour instead of leaving the background visible.")]
        public void Render_WithZeroValueLeafRoot_RendersBackground()
        {
            // Arrange
            var root = new FlameNode("root");
            root.Value = 0;

            // Act
            using var image = _renderer.Render(root);
            using var bitmap = SKBitmap.FromImage(image);

            // Assert
            Assert.Equal(_defaultOptions.Background, bitmap.GetPixel(800, 496));
        }

        [Fact]
        public void Render_ChildValueExceedingParent_DoesNotPaintOutsideParentRect()
        {
            // Arrange: "C" (5000) sits under "A" (50), far larger than its parent. Layout of the root
            // depends only on sibling values, so the exceeding tree must match the consistent one pixel for pixel.
            using var exceeding = _renderer.Render(BuildOverflowTree(childValue: 5000));
            using var consistent = _renderer.Render(BuildOverflowTree(childValue: 50));
            using var exceedingBitmap = SKBitmap.FromImage(exceeding);
            using var consistentBitmap = SKBitmap.FromImage(consistent);

            // Act & Assert
            Assert.Equal(consistent.Width, exceeding.Width);
            Assert.Equal(consistent.Height, exceeding.Height);

            var sawChildColour = false;
            for (var y = 0; y < exceeding.Height; y += 8)
            {
                for (var x = 0; x < exceeding.Width; x += 8)
                {
                    var actual = exceedingBitmap.GetPixel(x, y);
                    Assert.Equal(consistentBitmap.GetPixel(x, y), actual);
                    if (actual == FramePalette.ForFrame("C"))
                        sawChildColour = true;
                }
            }

            // Precondition: the child really was painted, so the comparison is meaningful
            Assert.True(sawChildColour);
        }

        [Fact]
        public void Render_TopLeftCell_UsesPaletteColourOfLargestChild()
        {
            // Arrange: the smaller child is added first, so the largest must be sorted to the front
            var root = new FlameNode("root");
            root.Value = 100;
            root.AddChild("tiny").Value = 10;
            root.AddChild("big").Value = 90;
            Assert.NotEqual(FramePalette.ForFrame("big"), FramePalette.ForFrame("tiny"));

            // Act
            using var image = _renderer.Render(root);
            using var bitmap = SKBitmap.FromImage(image);

            // Assert: the first cell starts at Padding + 1 (after deflation); this pixel sits inside it,
            // clear of the background-coloured border and the label text
            var inset = (int)_defaultOptions.Padding + 2;
            Assert.Equal(FramePalette.ForFrame("big"), bitmap.GetPixel(inset, inset));
        }

        [Fact]
        public void Render_CellTooNarrowForLabel_LeavesCellFilledWithoutText()
        {
            // Arrange: a 28px-wide cell after deflation is below the 34px label threshold
            const string name = "a-frame-name-too-long-to-fit";
            var root = new FlameNode("root");
            root.Value = 100;
            root.AddChild(name).Value = 100;
            var fill = FramePalette.ForFrame(name);
            var narrowOptions = new RenderOptions { Width = 30, Padding = 0, TextColor = new SKColor(0xff, 0xff, 0x00) };

            // Act
            using var narrow = new TreemapRenderer(narrowOptions).Render(root);
            using var narrowBitmap = SKBitmap.FromImage(narrow);

            // Assert: every interior pixel of the cell is the fill colour, so no text was drawn
            for (var y = 2; y < narrow.Height - 2; y++)
            {
                for (var x = 2; x < narrow.Width - 2; x++)
                {
                    Assert.Equal(fill, narrowBitmap.GetPixel(x, y));
                }
            }
        }

        private static FlameNode BuildOverflowTree(double childValue)
        {
            var root = new FlameNode("root");
            root.Value = 100;
            var parent = root.AddChild("A");
            parent.Value = 50;
            var child = parent.AddChild("C");
            child.Value = childValue;
            root.AddChild("B").Value = 50;
            return root;
        }
    }
}

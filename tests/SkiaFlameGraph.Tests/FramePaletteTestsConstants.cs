namespace SkiaFlameGraph.Tests
{
    internal static class FramePaletteTestsConstants
    {
        public const string HighlightedFunctionName = "highlightedFunction";
        public const string HighlightPattern = "^high";
        public const int SampleSize = 1000;
        public const double ExpectedUniquenessRatio = 0.9;
        public const int LongNameLength = 50_000;
        public const string EvilPattern = "(a+)+$";
        public const double MaxEvilPatternSeconds = 5;
    }
}
using Xunit;
using SkiaFlameGraph.Core.Parsing;

namespace SkiaFlameGraph.Tests
{
    public interface ISpeedscopeParserTests
    {
        void SampledProfile_AggregatesWeightsUpTheStack();
        void RecursiveFrames_AreMergedIntoOneBox();
        void EventedProfile_AttributesElapsedTime();
        void EmptyDocument_Throws();
        void EventedProfile_EndValueBeyondLastEvent_AttributesTailToRoot();
        void EventedProfile_UnclosedFrame_AttributesTailToOpenFrame();
        void EventedProfile_UnclosedFrames_RecordsWarning();
        void EventedProfile_MismatchedClose_IsCounted();
        void BuildTree_NegativeProfileIndex_ThrowsArgumentOutOfRange();
    }
}
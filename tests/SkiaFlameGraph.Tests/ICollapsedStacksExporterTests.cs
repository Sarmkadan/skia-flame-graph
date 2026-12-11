namespace SkiaFlameGraph.Tests;

public interface ICollapsedStacksExporterTests
{
    void ExportToFile_SiblingPrefixPath_IsRejected();
    void ExportToFile_BaseDirectoryItself_IsRejected();
    void ExportToFile_SubdirectoryPath_IsAccepted();
    void ExportToString_NamesWithSpaces_RoundTripThroughParser();
    void ExportToString_RootWithSelfTime_WritesRootOnlyLine();
    void ExportToString_PureIntermediateFrame_ProducesNoLine();
    void ExportToString_CommaDecimalCurrentCulture_WritesInvariantDecimal();
    void ExportToString_NamesWithSeparatorAndNewline_AreSanitizedToOneLinePerStack();
    void ExportToString_ThreeLevelTreeWithSiblings_ParseReproducesTotalsPerPath();
    void ExportToFile_ExistingFile_IsOverwritten();
}

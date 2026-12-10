namespace SkiaFlameGraph.Tests;

public interface ICollapsedStacksExporterTests
{
    void ExportToFile_SiblingPrefixPath_IsRejected();
    void ExportToFile_BaseDirectoryItself_IsRejected();
    void ExportToFile_SubdirectoryPath_IsAccepted();
    void ExportToString_NamesWithSpaces_RoundTripThroughParser();
}

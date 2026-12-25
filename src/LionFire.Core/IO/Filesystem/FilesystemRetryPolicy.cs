using System;
using System.IO;

namespace LionFire.IO;

public static class FilesystemRetryPolicy
{
    /// <summary>For a file that another program has open: gives up after about four seconds.</summary>
    public const string Default = "Filesystem-Retry-Timeout";

    /// <summary>Whether something may work if it's tried again in a moment. A folder that isn't there, or a disk that is full, stays so.</summary>
    public static bool IsPassing(IOException ex)
        => ex is not (DirectoryNotFoundException or FileNotFoundException or DriveNotFoundException or PathTooLongException or EndOfStreamException)
            && !(OperatingSystem.IsWindows() ? (ex.HResult & 0xFFFF) is 39 or 112 : ex.HResult is 28 or 30 or 122 or 69); // Full, read-only (Unix), over the quota

    public static class OnFileChange
    {
        public const string Slow = "OnFileChange-Slow";
        public const string Default = "OnFileChange";
        public const string Quick = "OnFileChange-Quick";
    }

    // Example:
    //private void ExampleUsage()
    //{
    //    ResiliencePipelineProvider<string> pipelineProvider = provider.GetRequiredService<ResiliencePipelineProvider<string>>();
    //    ResiliencePipeline pipeline = pipelineProvider.GetPipeline(FilesystemRetryPolicy.Default);
    //}
}

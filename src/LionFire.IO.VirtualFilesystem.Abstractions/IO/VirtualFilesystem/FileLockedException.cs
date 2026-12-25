#nullable enable
using System;
using System.IO;

namespace LionFire.IO;

/// <summary>A file could not be saved because another program has kept it open. It has been tried for a while: to try again at once is no use.</summary>
public class FileLockedException : IOException
{
    public FileLockedException(string path, Exception innerException)
        : base($"'{path}' could not be saved: another program has it open. It is as it was before.", innerException)
    {
        FilePath = path;
        HResult = innerException.HResult;
    }

    public string FilePath { get; }
}

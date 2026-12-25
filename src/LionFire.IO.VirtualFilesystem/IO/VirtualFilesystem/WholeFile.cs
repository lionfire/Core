#nullable enable
using System;
using System.IO;

namespace LionFire.IO;

/// <summary>
/// Saves files so that each is always whole: what is new goes to a temporary file beside it, which takes its place once it's finished. If
/// something goes wrong before that, such as a full disk, a crash or an object that can't be serialized, the old file is still there as it was.
/// </summary>
/// <remarks>
/// It stays the same file in what counts: a link still leads to it, its Unix permissions stay, and one that is read-only isn't replaced. But it
/// belongs to whoever saved it last, other hard links go on having the old content, and on Windows it gets the folder's permissions, not those
/// that were set on the file alone. It isn't forced to the disk, so what was saved just before a power failure can still be lost.
/// </remarks>
public static class WholeFile
{
    private const string TemporaryExtension = ".saving";

    /// <summary>Whether a file is one that is being saved, or is left over from a crash: nobody should see it as one of the folder's.</summary>
    public static bool IsTemporary(string path)
    {
        var name = Path.GetFileName(path.AsSpan());
        return name.Length > 33 && name[0] == '.' && name.EndsWith(TemporaryExtension, StringComparison.Ordinal);
    }

    /// <param name="write">Writes the new content. If it returns false or throws, nothing is saved.</param>
    /// <param name="retry">Runs what it is given again while another program has the file open, as long as it seems worth it, and then throws what that threw.</param>
    /// <exception cref="FileLockedException">Another program has kept the file open.</exception>
    /// <exception cref="DirectoryNotFoundException"/>
    /// <exception cref="UnauthorizedAccessException">The file is read-only, a folder, or not ours to change.</exception>
    public static void Write(string path, Func<Stream, bool> write, Action<Action>? retry = null)
    {
        retry ??= static action => action();
        var target = Path.GetFullPath(new FileInfo(path) is { LinkTarget: not null } link ? link.ResolveLinkTarget(returnFinalTarget: true)!.FullName : path);
        if (Directory.Exists(target)) throw new UnauthorizedAccessException($"'{path}' could not be saved: there is a folder of that name.");

        var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".{Guid.NewGuid():N}{TemporaryExtension}");
        try
        {
            FileStream file;
            try { file = Create(temporary, like: target); }
            catch (UnauthorizedAccessException) when (File.Exists(target))
            {
                // We may change this file, but not make one beside it.
                var content = new MemoryStream();
                if (write(content)) Try(() => File.WriteAllBytes(target, content.ToArray()));
                return;
            }
            using (file) if (!write(file)) return;
            Try(() => Replace(target, temporary));
        }
        finally
        {
            try { File.Delete(temporary); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // What went wrong first counts
        }

        void Try(Action action)
        {
            try { retry(action); }
            catch (IOException ex) when (IsLocked(ex)) { throw new FileLockedException(path, ex); }
        }
    }

    private static FileStream Create(string path, string like)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (OperatingSystem.IsWindows() || !File.Exists(like)) return new(path, options);

        // From the start, so that nobody can read what they may not. The process may take some of it away (umask), so it's set again.
        var mode = File.GetUnixFileMode(like);
        options.UnixCreateMode = mode | UnixFileMode.UserWrite;
        var file = new FileStream(path, options);
        try { File.SetUnixFileMode(file.SafeFileHandle, mode); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // Some filesystems have none
        return file;
    }

    private static void Replace(string target, string temporary)
    {
        // To replace a file, it's enough to be allowed to change its folder. Ask for what it takes to write to it, too: that also tells whether it's open.
        if (File.Exists(target)) using (new FileStream(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
        try { File.Move(temporary, target, overwrite: true); }
        catch (UnauthorizedAccessException ex) when (OperatingSystem.IsWindows() && File.Exists(target))
        {
            // What Windows says if somebody has it open who lets others write to it, but not remove it.
            throw new IOException(ex.Message, SharingViolation);
        }
    }

    private const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021);

    /// <summary>Whether that is because another program has the file open.</summary>
    public static bool IsLocked(IOException ex) => OperatingSystem.IsWindows()
        ? ex.HResult is SharingViolation or LockViolation
        : ex.HResult is 11 or 35 or 16 or 26; // EAGAIN (Linux, macOS), EBUSY, ETXTBSY
}

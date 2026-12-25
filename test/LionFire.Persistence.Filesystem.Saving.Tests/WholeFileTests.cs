#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LionFire;
using LionFire.Dependencies;
using LionFire.Hosting;
using LionFire.IO;
using LionFire.Persistence;
using LionFire.Persistence.Filesystem;
using LionFire.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed class WholeFileTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("WholeFile").FullName;
    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string PathOf(string name, string? content = null)
    {
        var path = Path.Combine(folder, name);
        if (content != null) File.WriteAllText(path, content);
        return path;
    }
    private static void Write(string path, string content) => WholeFile.Write(path, file => { file.Write(Encoding.UTF8.GetBytes(content)); return true; });
    private void AssertOnly(params string[] names) => Assert.Equal(names.Order(), Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order());

    [Fact]
    public void P_New_and_shorter()
    {
        var path = PathOf("a.txt");
        Write(path, "a long text");
        Assert.Equal("a long text", File.ReadAllText(path));
        Write(path, "short");
        Assert.Equal("short", File.ReadAllText(path));
        AssertOnly("a.txt");
    }

    [Fact]
    public void P_What_fails_halfway_leaves_the_old_file()
    {
        var path = PathOf("a.txt", "old");
        Assert.Throws<IOException>(() => WholeFile.Write(path, file => { file.Write(new byte[100_000]); throw new IOException("No space left on device"); }));
        WholeFile.Write(path, file => { file.WriteByte(1); return false; }); // What a serializer says that can't
        Assert.Equal("old", File.ReadAllText(path));

        Assert.Throws<IOException>(() => WholeFile.Write(PathOf("new.txt"), file => { file.WriteByte(1); throw new IOException("No space left on device"); }));
        AssertOnly("a.txt");
    }

    [Fact]
    public async Task P_Who_reads_meanwhile_sees_one_or_the_other()
    {
        var contents = new[] { new string('a', 300_000), new string('b', 500_000) };
        var path = PathOf("a.txt", contents[0]);
        using var isOver = new CancellationTokenSource();
        var reading = Task.Run(() =>
        {
            int count = 0;
            for (; !isOver.IsCancellationRequested; count++)
            {
                using var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                Assert.Contains(file.ReadToEnd(), contents);
            }
            return count;
        });
        try { for (int i = 0; i < 300; i++) Write(path, contents[i % 2]); }
        finally { isOver.Cancel(); }
        Assert.InRange(await reading, 10, int.MaxValue);
    }

    [Fact]
    public void P_A_link_stays_one()
    {
        if (OperatingSystem.IsWindows()) return; // Needs a privilege
        Directory.CreateDirectory(PathOf("there"));
        var file = PathOf("there/file.txt", "old");
        File.CreateSymbolicLink(PathOf("link.txt"), "there/file.txt");
        Write(PathOf("link.txt"), "new");
        Assert.Equal("new", File.ReadAllText(file));
        Assert.Equal("there/file.txt", new FileInfo(PathOf("link.txt")).LinkTarget);
        Assert.Single(Directory.GetFiles(PathOf("there")));
    }

    [Theory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite)]
    public void P_Permissions_stay(UnixFileMode mode)
    {
        if (OperatingSystem.IsWindows()) return;
        var path = PathOf("a.txt", "old");
        File.SetUnixFileMode(path, mode);
        Write(path, "new");
        Assert.Equal(("new", mode), (File.ReadAllText(path), File.GetUnixFileMode(path)));
    }

    [Fact]
    public void F_A_read_only_file_stays()
    {
        if (Environment.IsPrivilegedProcess) return; // May do everything
        var path = PathOf("a.txt", "old");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        var stopwatch = Stopwatch.StartNew();
        Assert.Throws<UnauthorizedAccessException>(() => WholeFile.Write(path, _ => true, Persister().ResiliencePipeline.Execute));
        Assert.InRange(stopwatch.Elapsed.TotalSeconds, 0, 0.5);
        Assert.Equal("old", File.ReadAllText(path));
        AssertOnly("a.txt");
        File.SetAttributes(path, FileAttributes.Normal);
    }

    [Fact]
    public void P_In_a_folder_where_nothing_can_be_added()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess) return;
        var path = PathOf("a.txt", "old and longer");
        var mode = File.GetUnixFileMode(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Write(path, "new");
            Assert.Equal("new", File.ReadAllText(path));
            Assert.Throws<UnauthorizedAccessException>(() => Write(PathOf("b.txt"), "new"));
        }
        finally { File.SetUnixFileMode(folder, mode); }
        AssertOnly("a.txt");
    }

    [Fact]
    public void F_No_folder_or_a_folder_in_its_place()
    {
        var stopwatch = Stopwatch.StartNew();
        Assert.Throws<DirectoryNotFoundException>(() => WholeFile.Write(PathOf("none/a.txt"), _ => true, Persister().ResiliencePipeline.Execute));
        Directory.CreateDirectory(PathOf("b"));
        Assert.Throws<UnauthorizedAccessException>(() => WholeFile.Write(PathOf("b"), _ => true, Persister().ResiliencePipeline.Execute));
        Assert.InRange(stopwatch.Elapsed.TotalSeconds, 0, 0.5); // Without trying again
        AssertOnly("b");
    }

    #region Through the persister

    private static FilesystemPersister Persister() => persister.Value;
    private static readonly Lazy<FilesystemPersister> persister = new(() =>
    {
        LionFireEnvironment.IsMultiApplicationEnvironment = false; // The persister looks itself up in the application's services
        var services = new ServiceCollection().AddLogging().AddOptions().AddPersisters().AddNewtonsoftJson().AddFilesystemPersister()
            .Configure<FilesystemPersisterOptions>(o => o.MaxObjectFileLength = 1_000_000).BuildServiceProvider();
        (DependencyContext.Current ??= new DependencyContext()).ServiceProvider = services;
        return services.GetRequiredService<FilesystemPersister>();
    });

    [Fact]
    public async Task F_A_file_that_is_too_long_is_not_read()
    {
        var (good, tooLong) = (PathOf("good.json", $"\"{new string('a', 999_998)}\""), PathOf("long.json", $"\"{new string('a', 999_999)}\""));

        Assert.Equal(999_998, (await Persister().Retrieve<string>((IFileReference)new FileReference<string>(good))).Value!.Length);
        var error = await Assert.ThrowsAnyAsync<Exception>(() => Persister().Retrieve<string>((IFileReference)new FileReference<string>(tooLong)));
        Assert.Contains(tooLong, error.Message);
        Assert.Contains("1000001", error.Message);
        Assert.Equal(1_000_001, (await Persister().Retrieve<byte[]>((IFileReference)new FileReference<byte[]>(tooLong))).Value!.Length); // Such as a picture
    }

    [Fact]
    public async Task F_A_locked_file_is_given_up_after_a_few_seconds()
    {
        var path = PathOf("a.json", "\"old\"");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var stopwatch = Stopwatch.StartNew();
            var error = await Assert.ThrowsAsync<FileLockedException>(() => Persister().Write(path, "new"));
            Assert.InRange(stopwatch.Elapsed.TotalSeconds, 2.5, 8);
            Assert.Contains(path, error.Message);
            Assert.Equal(path, error.FilePath);
        }
        Assert.Equal("\"old\"", File.ReadAllText(path));
        AssertOnly("a.json"); // Nor as another kind of file instead
    }

    [Fact]
    public async Task P_A_file_that_is_locked_for_a_moment()
    {
        var path = PathOf("a.json", "\"old\"");
        var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var writing = Persister().Write(path, "new");
        await Task.Delay(700);
        Assert.False(writing.IsCompleted);
        file.Dispose();
        await writing;
        Assert.Equal("\"new\"", File.ReadAllText(path));
        AssertOnly("a.json");
    }

    public class Settings
    {
        public string Name { get; set; } = "";
        public string[] Long => [.. Enumerable.Repeat(Name, 20_000)]; // More than fits in a buffer
        public bool Fails;
        public string Last => Fails ? throw new InvalidOperationException("can't be saved") : "end";
    }

    [Fact]
    public async Task F_An_object_that_cant_be_serialized_leaves_the_old_file()
    {
        var path = PathOf("a.json");
        await Persister().Write(path, new Settings { Name = "old" });
        var old = File.ReadAllText(path);
        Assert.Contains("end", old);
        await Assert.ThrowsAnyAsync<Exception>(() => Persister().Write(path, new Settings { Name = "new", Fails = true }));
        Assert.Equal(old, File.ReadAllText(path));
        AssertOnly("a.json");
    }

    [Fact]
    public async Task P_What_is_left_of_a_crash_isnt_listed()
    {
        PathOf("a.json", "1");
        PathOf($".{Guid.NewGuid():N}.saving", "ha");
        PathOf(".hidden.saving", "somebody's own");
        var names = (await Persister().List(folder))!.Select(l => l.Name).Order();
        Assert.Equal([".hidden.saving", "a.json"], names);
    }

    #endregion
}

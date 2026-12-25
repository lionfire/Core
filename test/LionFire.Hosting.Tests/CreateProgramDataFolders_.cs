using LionFire;
using LionFire.Applications;
using Xunit;

namespace CreateProgramDataFolders_;

/// <summary>The place for all programs' data is a setting of the whole process: these tests give it a folder of their own, and run one by one.</summary>
public sealed class _CreateProgramDataFolders : IDisposable
{
    private readonly string? before = LionFireEnvironment.Directories.ProgramData;
    private readonly string root = Directory.CreateTempSubdirectory("programdata").FullName;

    public _CreateProgramDataFolders() => LionFireEnvironment.Directories.ProgramData = root;

    public void Dispose()
    {
        LionFireEnvironment.Directories.ProgramData = before;
        Directory.Delete(root, true);
    }

    private static void Create(AppInfo appInfo) => AppDirectories.CreateProgramDataFolders(appInfo, new AppDirectories(appInfo));

    [Fact]
    public void MakesOneForTheCompanyAndOneForTheProgram()
    {
        Create(new AppInfo { OrgName = "Acme", DataDirName = "Rocket" });
        Assert.Equal([Path.Combine(root, "Acme"), Path.Combine(root, "Acme", "Rocket")], Folders());
    }

    [Fact]
    public void InitializeDoesTheSame()
    {
        new AppDirectories(new AppInfo { OrgName = "Acme", DataDirName = "Rocket" }).Initialize();
        Assert.True(Directory.Exists(Path.Combine(root, "Acme", "Rocket")));
    }

    [Fact]
    public void LeavesWhatIsThere()
    {
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Acme", "Rocket")).FullName, "kept.txt");
        File.WriteAllText(file, "kept");
        Create(new AppInfo { OrgName = "Acme", DataDirName = "Rocket" });
        Create(new AppInfo { OrgName = "Acme", DataDirName = "Other" });
        Assert.Equal("kept", File.ReadAllText(file));
        Assert.Equal(3, Folders().Length);
    }

    [Fact]
    public void MakesOnlyTheCompanysWhenTheProgramHasNone()
    {
        Create(new AppInfo { OrgName = "Acme" });
        Assert.Equal([Path.Combine(root, "Acme")], Folders());
    }

    private string[] Folders() => [.. Directory.GetDirectories(root, "*", SearchOption.AllDirectories).Order()];
}

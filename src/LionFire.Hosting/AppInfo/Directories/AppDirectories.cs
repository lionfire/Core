using LionFire.Dependencies;
using LionFire.Ontology;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;

namespace LionFire.Applications;

public class AppDirectories 
{
    public AppInfo AppInfo { get; }

    public AppDirectories(AppInfo appInfo)
    {
        AppInfo = appInfo;
    }
    
    public void Initialize()
    {
        //appDir = AppInfo.CustomAppDirName;
        CreateProgramDataFolders(AppInfo, this);
    }

    private string CompanyName => AppInfo.OrgName;

    #region Derived

    /// <summary>
    /// C:\Users\{username}\AppData\Local\{OrgName}
    /// </summary>
    public string CompanyLocalAppDataPath => Path.Combine(LionFireEnvironment.Directories.LocalAppData, CompanyName);

    /// <summary>
    /// C:\ProgramData\{CompanyName}
    /// </summary>
    public string? CompanyProgramData 
        => (LionFireEnvironment.Directories.ProgramData == null || string.IsNullOrWhiteSpace(CompanyName))
        ? null 
        : Path.Combine(LionFireEnvironment.Directories.ProgramData, CompanyName);

    // TODO: Move VosAppHost AppDir finding logic (looking for application.json) into here
    public string? AppDir
    {
        get
        {
            return appDir ?? AppInfo.AppDir; // TODO REVIEW and refactor Initialize's appInfo.CustomAppDirName
//#if UNITY
//                // TOUNITY TODO: Inject this from UnityHost
//                return UnityEngine.Application.dataPath;
//                //				return UnityEngine.Application.persistentDataPath;
//#else
//                return appDir ??= AppInfo.DetectAppDir();
//#endif
        }
    }
    private string? appDir;

    #endregion

    #region Methods

    /// <summary>
    /// c:\ProgramData\{CompanyName}\{AppDataDirName}
    /// </summary>
    public string? AppProgramDataDir => GetProgramDataDir(AppInfo.EffectiveDataDirName);

    #region (Parameterized) Custom Data Dir in ProgramData

    /// <summary>
    /// c:\ProgramData\{CompanyName}\{namedDataDir}
    /// </summary>
    /// <param name="namedDataDir"></param>
    /// <returns></returns>
    public string? GetProgramDataDir(string? namedDataDir) => (LionFireEnvironment.Directories.ProgramData == null || namedDataDir == null) ? null : Path.Combine(LionFireEnvironment.Directories.ProgramData, CompanyName, namedDataDir);

    #endregion


    #region Create Program Data Folders

    /// <summary>
    /// Creates <see cref="CompanyProgramData"/> and <see cref="AppProgramDataDir"/> where they are missing. One that is null is left out.
    /// </summary>
    // TODO REVIEW: Eliminate appInfo parameter?  It should be redundant to appDirectories
    public static void CreateProgramDataFolders(AppInfo appInfo, AppDirectories appDirectories)
    {
        foreach (var folder in new[] { appDirectories.CompanyProgramData, appDirectories.AppProgramDataDir })
        {
            if (folder == null || Directory.Exists(folder)) continue;
            Console.WriteLine("Creating " + folder);
            Directory.CreateDirectory(folder);
        }
    }

    #endregion

    #endregion
}

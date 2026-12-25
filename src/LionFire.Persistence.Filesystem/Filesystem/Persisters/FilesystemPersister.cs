using LionFire.Dependencies;
using LionFire.ExtensionMethods.Collections;
using LionFire.ExtensionMethods.Persistence.Filesystem;
using LionFire.Hosting;
using LionFire.IO;
using LionFire.Persistence.Filesystemlike;
using LionFire.Persistence.Persisters;
using LionFire.Referencing;
using LionFire.Serialization;
using LionFire.Structures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Registry;

//using NLog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LionFire.Persistence.Filesystem;

public static class FilesystemPersisterEventIds
{
    public const int ReadAllText = 1000;
    public const int ReadAllBytes = 1010;
    public const int OpenStream = 2000;
}
/// <summary>
/// Persists using NativeFilesystem implementation of IVirtualFilesystem, as well as .NET-provided System.IO filesystem methods.
/// </summary>
public class FilesystemPersister : VirtualFilesystemPersisterBase<IFileReference, FilesystemPersisterOptions>, IPersister<IFileReference>
{

    #region Static

    public static FilesystemPersister Current { get; } = ServiceLocator.Get<FilesystemPersister>();

    #endregion

    #region Metrics

    private static readonly Meter Meter = new("LionFire.Persistence.Filesystem", "1.0");
    private static readonly Counter<long> ExistsC = Meter.CreateCounter<long>("Exists");
    private static readonly Counter<long> FileExistsC = Meter.CreateCounter<long>("FileExists");
    private static readonly Counter<long> DirectoryExistsC = Meter.CreateCounter<long>("DirectoryExists");

    private static readonly Counter<long> ReadAllTextC = Meter.CreateCounter<long>("ReadAllText");
    private static readonly Counter<long> ReadAllBytesC = Meter.CreateCounter<long>("ReadAllBytes");
    private static readonly Counter<long> WriteBytesC = Meter.CreateCounter<long>("WriteBytes");
    private static readonly Counter<long> WriteTextC = Meter.CreateCounter<long>("WriteText");

    private static readonly Counter<long> OpenReadStreamC = Meter.CreateCounter<long>("OpenReadStream");
    private static readonly Counter<long> OpenReadStreamExC = Meter.CreateCounter<long>("OpenReadStreamEx.");
    private static readonly Counter<long> OpenReadWriteStreamC = Meter.CreateCounter<long>("OpenReadWriteStream");

    private static readonly Counter<long> ListC = Meter.CreateCounter<long>("List");

    private static readonly Counter<long> CreateDirectoryC = Meter.CreateCounter<long>("CreateDirectory");
    #endregion

    #region Dependencies

    #region Optional

    /// <summary>For saving a file that another program has open at the moment. See <see cref="FilesystemRetryPolicy.Default"/>.</summary>
    public ResiliencePipeline ResiliencePipeline { get; }

    #endregion

    #endregion

    #region Construction

    public FilesystemPersister(ISerializationProvider serializationProvider
        , IOptionsMonitor<FilesystemPersisterOptions> optionsMonitor
        , IPersistenceConventions itemKindIdentifier
        , SerializationOptions serializationOptions
        , IServiceProvider serviceProvider)
        : this(serializationProvider, null, optionsMonitor, itemKindIdentifier, serializationOptions, serviceProvider)
    {
    }
    public FilesystemPersister(ISerializationProvider serializationProvider
        , string name
        , IOptionsMonitor<FilesystemPersisterOptions> options
        , IPersistenceConventions itemKindIdentifier
        , SerializationOptions serializationOptions
        , IServiceProvider serviceProvider)
        : base(name, serializationProvider, options, itemKindIdentifier, serializationOptions, serviceProvider)
    {
        if (serviceProvider.GetService<ResiliencePipelineProvider<string>>()?.TryGetPipeline(FilesystemRetryPolicy.Default, out var p) == true)
        {
            ResiliencePipeline = p;
        }
        else ResiliencePipeline = defaultPipeline.Value;
    }

    private static readonly Lazy<ResiliencePipeline> defaultPipeline = new(() => new ResiliencePipelineBuilder().AddDefaultFilesystemRetry().Build());

    #endregion

    public override IFileReference PathToReference(string fsPath) => (FileReference<object>)fsPath;

    //protected override PersistenceContext DeserializingContext => deserializingContext;
    //private readonly PersistenceContext deserializingContext = new PersistenceContext
    //{
    //    SerializationProvider = DependencyLocator.TryGet<ISerializationProvider>(),
    //    Deserialization = new DeserializePersistenceContext
    //    {
    //        PathToStream = FSPersistenceExtensions.PathToReadStream,
    //        PathToBytes = FSPersistenceExtensions.PathToBytes,
    //        PathToString = FSPersistenceExtensions.PathToString,
    //    }
    //};

    public override IVirtualFilesystem VirtualFilesystem => ManualSingleton<NativeFilesystem>.GuaranteedInstance;

    #region IO

    public override IOCapabilities Capabilities => IOCapabilities.All;


    #region Read

    public override Task<Stream> ReadStream(string path)
    {
        FileStream fs;
        try
        {
            l.LogDebug(FilesystemPersisterEventIds.OpenStream, "Opening Read Stream: {Path}", path);
            fs = new FileStream(path, FileMode.Open);
        }
        catch (IOException ex)
        {
            Debug.WriteLine(ex);
            OpenReadStreamExC.IncrementWithContext();
            throw;
        }
        OpenReadStreamC.IncrementWithContext();
        return Task.FromResult<Stream>(fs);
    }
    public override Task<string> ReadString(string path) => Task.Run(() =>
           {
               ReadAllTextC.IncrementWithContext();
               l.LogDebug(FilesystemPersisterEventIds.ReadAllText, "Reading text: {Path}", path);
               return File.ReadAllText(path, PersistenceOptions.Encoding);
           });
    public override Task<byte[]> ReadBytes(string path) => Task.Run(() =>
    {
        ReadAllBytesC.IncrementWithContext();
        l.LogDebug(FilesystemPersisterEventIds.ReadAllBytes, "Reading bytes: {Path}", path);
        return File.ReadAllBytes(path);
    });

    protected override Task<long?> GetLength(string path) => Task.Run<long?>(() => new FileInfo(path) is { Exists: true } file ? file.Length : null);

    #endregion

    #region Write

    /// <summary>
    /// Directly into the file: whoever writes to the stream might not finish, and that can't be told from here. What this class saves itself goes
    /// through <see cref="WholeFile"/>.
    /// </summary>
    public override Task<Stream> WriteStream(string path, ReplaceMode replaceMode)
    {
        OpenReadWriteStreamC.IncrementWithContext();
        //Execute<Stream>(() => // TODO: ResiliencePipeline
        //{
        //WriteStreamAttemptC.IncrementWithContext(); // TODO: Separate counter to track retries and this top level call, or else track failures somehow?
        l.LogDebug(FilesystemPersisterEventIds.OpenStream, "Opening ReadWrite Stream: {Path}", path);
        return Task.FromResult<Stream>(new FileStream(path, replaceMode.ToFileMode()));
        //});
    }

    public override Task WriteBytes(string path, byte[] bytes, ReplaceMode replaceMode)
        => Task.Run(() =>
        {
            WriteBytesC.IncrementWithContext();
            Save(path, file =>
            {
                //WriteBytesAttemptC.IncrementWithContext(); // TODO: Separate counter to track retries and this top level call, or else track failures somehow?
                l.LogDebug("Writing {Length} bytes to {Path}", bytes.Length, path);
                file.Write(bytes);
            });
        });

    public override Task WriteString(string path, string str, ReplaceMode replaceMode) => Task.Run(() =>
    {
        WriteTextC.IncrementWithContext();
        Save(path, file =>
        {
            //WriteTextAttemptC.IncrementWithContext(); // TODO: Separate counter to track retries and this top level call, or else track failures somehow?
            l.LogDebug("Writing {Length} characters of text to {Path}", str.Length, path);
            using var writer = new StreamWriter(file, leaveOpen: true); // UTF-8 without a mark, as File.WriteAllText does
            writer.Write(str);
        });
    });

    public override Task<SerializationResult> SerializeToStream<T>(T obj, string fsPath, ISerializationStrategy strategy, ReplaceMode replaceMode, PersistenceOperation? operation, PersistenceContext? context)
        => Task.Run(() =>
        {
            OpenReadWriteStreamC.IncrementWithContext();
            l.LogDebug("Writing {Type} to {Path}", typeof(T).Name, fsPath);
            if (replaceMode.ToFileMode() == FileMode.Open && !File.Exists(fsPath)) throw new FileNotFoundException(null, fsPath);
            SerializationResult? result = null;
            WholeFile.Write(fsPath, file => (result = strategy.ToStream(obj, file, operation, context)).IsSuccess, ResiliencePipeline.Execute);
            return result!;
        });

    private void Save(string path, Action<Stream> write)
        => WholeFile.Write(path, file => { write(file); return true; }, ResiliencePipeline.Execute);

    #endregion

    #region ReadMeta

    // TODO
    // Simple meta: Get File size, mod date
    // Full meta: permissions, NTFS attributes

    #endregion

    #region List

    public override Task<string[]> GetFiles(string dir, string pattern)
        => Task.Run(() =>
        {
            ListC.IncrementWithContext();
            l.LogDebug("GetFiles: {Path}, pattern: {Pattern}", dir, pattern);
            return System.IO.Directory.GetFiles(dir, pattern);
        });

    #endregion

    #endregion

    #region Directories

    public override Task CreateDirectory(string path) => Task.Run(() =>
    {
        CreateDirectoryC.IncrementWithContext();
        l.LogDebug("Creating directory: {Path}", path);
        Directory.CreateDirectory(path);
    }); // TODO SECURITY - set permissions to all users writable

    #endregion

    #region Retrieve

    #region Exists

    public override async Task<bool> Exists(string fsPath)
    {
        ExistsC.IncrementWithContext();
        return await FileExists(fsPath).ConfigureAwait(false) ? true : await DirectoryExists(fsPath).ConfigureAwait(false);
    }

    public Task<bool> FileExists(string path) => Task.Run(() =>
    {
        FileExistsC.IncrementWithContext();
        l.LogDebug("Retrieving File Exists:  {Path}", path);
        return File.Exists(path);
    });
    public override Task<bool> DirectoryExists(string path) => Task.Run(() =>
    {
        DirectoryExistsC.IncrementWithContext();
        l.LogDebug("Retrieving Directory Exists:  {Path}", path);
        return Directory.Exists(path);
    });


    #endregion

    #endregion

    #region Delete

    public override Task<bool?> DeleteFile(string fsPath) => Task.Run(() => { File.Delete(fsPath); return (bool?)null; });
    public override Task<bool?> DeleteDirectory(string fsPath) => Task.Run(() => { Directory.Delete(fsPath); return (bool?)null; });

    #endregion

    #region IMPORTED - REVIEW all, move to base class

    #region (Static) Directory accessors

#if UNUSED
    /// <summary>
    /// WARNING REVIEW: If files have multiple extensions, there may be strange behavior
    /// </summary>
    /// <param name="namePath"></param>
    /// <returns></returns>
    public List<string> GetFilePathsForNamePath(string namePath) // MOVE to VOS
    {
        var paths = new List<string>();

        string name = Path.GetFileName(namePath);

        string dirPath = Path.GetDirectoryName(namePath);

        l.LogDebug($"[FS DirExists] {dirPath}"); // Replace with OTel counter?
        if (Directory.Exists(dirPath)) // FILESYSTEMIO
        {
            l.LogDebug($"[FS List] {dirPath}"); // Replace with OTel counter?
            var fileList = Directory.GetFiles(dirPath, name + "*").OfType<string>();  // FILESYSTEMIO
            string nameWithoutExtension = Path.GetFileNameWithoutExtension(namePath);
            if (nameWithoutExtension != name)
            {
                l.LogDebug($"[FS List] {dirPath}"); // Replace with OTel counter?
                fileList = fileList.Concat(Directory.GetFiles(dirPath, nameWithoutExtension + "*").OfType<string>()).Distinct();
            }

            foreach (var potentialPath in fileList)
            {
                string potentialName = GetNameFromFileName(potentialPath);
                if (potentialName == name
                    || potentialName == nameWithoutExtension
                    )
                {
                    paths.Add(potentialPath);
                }
            }

        }
        return paths;
    }


    public string GetNameFromFileName(string filename) // MOVE to VOS
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(filename);

        int indexOfNameEnd = name.IndexOf(PersistenceOptions.EndOfNameMarker);

        if (indexOfNameEnd != -1)
        {
            name = name.Substring(0, indexOfNameEnd);
        }
        //else
        //{
        //    name = 
        //}

        //// TODO: detect type name in brackets: []
        //if (name.EndsWith("]"))
        //{
        //    int index = name.LastIndexOf("[");
        //    if (index != -1)
        //    {
        //        name = name.Substring(0, index);
        //    }
        //}

        return name;
    }
#endif

    #region Metadata

    //private static Vob VFSMetadata // TOPORT
    ////private Vob<FSMetaData> FSMetadata // TODO
    //{
    //    get
    //    {
    //        if (fsMetadata == null)
    //        {
    //            fsMetadata = Vos.Default["/`/fs/md"];
    //        }
    //        return fsMetadata;
    //    }
    //}
    //private static Vob fsMetadata;

    private class FSMetaData
    {
        public Type DefaultType = null;
    }

    // MOVE to Vos (or VosApp?)
    private static Type GetDefaultChildTypeForPath(string path) => throw new NotImplementedException("TOPORT");//#if AOT // TOPORT//            var metadata = VFSMetadata[path].AsType(typeof(FSMetaData)) as FSMetaData;//#else//            var metadata = VFSMetadata[path].AsType<FSMetaData>();//#endif//            if (metadata == null) return null;//            return metadata.DefaultType;

    #endregion

    #endregion

    private static readonly Microsoft.Extensions.Logging.ILogger l = Log.Get<FilesystemPersister>();

    #endregion

}

// REVIEW - is there a way to do this?
//public static class PersisterBaseExtensions
//{
//    public static Task<IGetResult<TValue>> Retrieve<TValue, TReference>(this IPersister<IFileReference> persister, FileReference reference)
//        => persister.Retrieve<TValue>((TReference)reference.Path);
//}


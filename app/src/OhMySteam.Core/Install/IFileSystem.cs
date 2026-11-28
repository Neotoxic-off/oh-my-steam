namespace OhMySteam.Core.Install;

/// <summary>The filesystem operations the installer needs, abstracted so it can be unit-tested.</summary>
public interface IFileSystem
{
    bool FileExists(string path);

    void CopyFile(string source, string destination, bool overwrite);

    void DeleteFile(string path);
}

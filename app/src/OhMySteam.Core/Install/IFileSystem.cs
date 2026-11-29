using System.Diagnostics.CodeAnalysis;

namespace OhMySteam.Core.Install;

/// <summary>The filesystem operations the installer and theme activator need, abstracted so they can be unit-tested.</summary>
public interface IFileSystem
{
    bool FileExists(string path);

    void CopyFile(string source, string destination, bool overwrite);

    void DeleteFile(string path);

    void CreateDirectory(string path);

    void WriteAllText(string path, string contents);

    void MoveFile(string source, string destination, bool overwrite);

    /// <summary>Reads a whole text file; false when the file or its directory does not exist.</summary>
    bool TryReadAllText(string path, [NotNullWhen(true)] out string? contents);
}

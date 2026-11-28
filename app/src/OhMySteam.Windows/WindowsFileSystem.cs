using System.IO;
using OhMySteam.Core.Install;

namespace OhMySteam.Windows;

/// <summary>The real filesystem, backing <see cref="IFileSystem"/> in production.</summary>
public sealed class WindowsFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public void CopyFile(string source, string destination, bool overwrite) =>
        File.Copy(source, destination, overwrite);

    public void DeleteFile(string path) => File.Delete(path);
}

using System.Diagnostics.CodeAnalysis;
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

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void WriteAllText(string path, string contents) => File.WriteAllText(path, contents);

    public void MoveFile(string source, string destination, bool overwrite) =>
        File.Move(source, destination, overwrite);

    public bool TryReadAllText(string path, [NotNullWhen(true)] out string? contents)
    {
        try
        {
            contents = File.ReadAllText(path);
            return true;
        }
        catch (FileNotFoundException)
        {
            contents = null;
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            contents = null;
            return false;
        }
    }
}

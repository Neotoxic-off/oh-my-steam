using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using OhMySteam.Core.Install;

namespace OhMySteam.Core.Tests.Install;

/// <summary>An in-memory filesystem that records every text write, for installer and activator tests.</summary>
public sealed class FakeFileSystem(params string[] existing) : IFileSystem
{
    private readonly Dictionary<string, string> _files =
        existing.ToDictionary(path => path, _ => string.Empty, StringComparer.OrdinalIgnoreCase);

    private readonly List<string> _writes = [];
    private int _moves;

    /// <summary>When set, the move with this 1-based number throws an <see cref="IOException"/>.</summary>
    public int? FailingMove { get; init; }

    public IReadOnlyDictionary<string, string> Files => _files;

    /// <summary>Paths passed to <see cref="WriteAllText"/>, in order.</summary>
    public IReadOnlyList<string> Writes => _writes;

    public bool FileExists(string path) => _files.ContainsKey(path);

    public void CopyFile(string source, string destination, bool overwrite) =>
        _files[destination] = _files.GetValueOrDefault(source, string.Empty);

    public void DeleteFile(string path) => _files.Remove(path);

    public void CreateDirectory(string path)
    {
    }

    public void WriteAllText(string path, string contents)
    {
        _files[path] = contents;
        _writes.Add(path);
    }

    public void MoveFile(string source, string destination, bool overwrite)
    {
        _moves++;
        if (_moves == FailingMove)
        {
            throw new IOException($"{destination} is in use.");
        }

        if (!overwrite && _files.ContainsKey(destination))
        {
            throw new IOException($"{destination} already exists.");
        }

        _files[destination] = _files[source];
        _files.Remove(source);
    }

    public bool TryReadAllText(string path, [NotNullWhen(true)] out string? contents) =>
        _files.TryGetValue(path, out contents);
}

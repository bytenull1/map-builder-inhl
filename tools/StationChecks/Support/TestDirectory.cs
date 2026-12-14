using System;
using System.IO;

namespace MapBuilder;

internal sealed class TestDirectory : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "map-builder-tests", Guid.NewGuid().ToString("N"));

    internal TestDirectory() => Directory.CreateDirectory(root);
    internal string PathAt(params string[] path) => Path.Combine([root, .. path]);
    public void Dispose() => Directory.Delete(root, recursive: true);
}

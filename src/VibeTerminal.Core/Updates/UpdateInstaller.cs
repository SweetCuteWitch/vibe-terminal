namespace VibeTerminal.Core.Updates;

/// <summary>Puts a downloaded version in place of the running one. Windows lets a running exe be renamed
/// but not overwritten or deleted, so every replaced file is first moved aside to "*.old" and those
/// leftovers are removed on the next start. Only files listed in the leftovers list are ever deleted:
/// the exe may live on the Desktop or in Downloads among the user's own files.</summary>
public static class UpdateInstaller
{
    public const string OldSuffix = ".old";
    public const string LeftoversFile = "VibeTerminal.update-leftovers.txt";

    /// <summary>Copies every file of <paramref name="newDir"/> into <paramref name="appDir"/>.
    /// All or nothing: if any file fails, the files already replaced are put back and the error is rethrown.</summary>
    public static void Apply(string newDir, string appDir)
    {
        CleanupOld(appDir);
        var done = new List<(string Target, string? Old)>();
        try
        {
            foreach (var src in Directory.EnumerateFiles(newDir, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(appDir, Path.GetRelativePath(newDir, src));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string? old = null;
                if (File.Exists(target))
                {
                    old = FreeOldName(target);
                    File.Move(target, old);
                }
                done.Add((target, old));
                File.Copy(src, target);
            }
            var moved = done.Where(d => d.Old != null).Select(d => Path.GetRelativePath(appDir, d.Old!));
            File.AppendAllLines(Path.Combine(appDir, LeftoversFile), moved);
        }
        catch
        {
            for (int i = done.Count - 1; i >= 0; i--)
            {
                var (target, old) = done[i];
                try
                {
                    if (File.Exists(target)) File.Delete(target);
                    if (old != null) File.Move(old, target);
                }
                catch { /* best effort: keep restoring the rest */ }
            }
            throw;
        }
    }

    /// <summary>Deletes what earlier updates moved aside; ones still locked stay listed for the next time.</summary>
    public static void CleanupOld(string appDir)
    {
        var list = Path.Combine(appDir, LeftoversFile);
        if (!File.Exists(list)) return;
        try
        {
            var root = Path.GetFullPath(appDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var left = new List<string>();
            foreach (var line in File.ReadAllLines(list).Where(l => l.Length > 0).Distinct())
            {
                var path = Path.GetFullPath(Path.Combine(appDir, line));
                // Never anything outside the app folder or not made by Apply, whatever the list says.
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !path.EndsWith(OldSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                try { File.Delete(path); }
                catch (IOException) { left.Add(line); }
                catch (UnauthorizedAccessException) { left.Add(line); }
            }
            if (left.Count == 0) File.Delete(list);
            else File.WriteAllLines(list, left);
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static string FreeOldName(string target)
    {
        var old = target + OldSuffix;
        if (!File.Exists(old)) return old;
        try { File.Delete(old); return old; }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        // Still locked (that old version is somehow running): park this one under another name.
        return target + "." + Guid.NewGuid().ToString("N")[..8] + OldSuffix;
    }
}

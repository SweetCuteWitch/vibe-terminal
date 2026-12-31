using System.Text.RegularExpressions;

namespace VibeTerminal.Core.Input;

public enum LinkKind { Web, File, Folder }

public sealed record LinkTarget(LinkKind Kind, string Target)
{
    private const string Leading = "([{<\"'`│«";
    private const string Trailing = ")]}>\"'`.,;:!?│»";
    private static readonly Regex LineSuffix = new(@"(:\d+){1,2}$|#L\d+(-L?\d+)?$|\(\d+(,\d+)?\)$", RegexOptions.CultureInvariant);

    /// <summary>What a Ctrl+click on <paramref name="text"/> (a word the terminal selected) should open:
    /// a web link, or a file/folder that exists (relative paths are taken from <paramref name="baseDir"/>).</summary>
    public static LinkTarget? Resolve(string text, string baseDir)
    {
        var s = Trim(text);
        if (s.Length == 0 || s.Any(char.IsControl)) return null;
        bool spaced = s.Any(char.IsWhiteSpace);

        if (s.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) s = "https://" + s;
        if (Uri.TryCreate(s, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                return uri.Host.Length > 0 && !spaced ? new LinkTarget(LinkKind.Web, s) : null;
            if (uri.IsFile) return Existing(uri.LocalPath);
            if (!LooksLikeDrivePath(s)) return null;   // javascript:, mailto: etc. are not opened
        }
        return Existing(s, baseDir);
    }

    private static bool LooksLikeDrivePath(string s) => s.Length >= 3 && char.IsLetter(s[0]) && s[1] == ':' && s[2] is '\\' or '/';

    private static LinkTarget? Existing(string path, string? baseDir = null)
    {
        foreach (var candidate in new[] { path, LineSuffix.Replace(path, "") }.Distinct())
        {
            if (candidate.Length == 0) continue;
            try
            {
                var full = Path.GetFullPath(Path.IsPathRooted(candidate) || baseDir == null ? candidate : Path.Combine(baseDir, candidate));
                var trimmed = full.Length > 3 ? full.TrimEnd('\\', '/') : full;
                if (File.Exists(trimmed)) return new LinkTarget(LinkKind.File, trimmed);
                if (Directory.Exists(trimmed)) return new LinkTarget(LinkKind.Folder, trimmed);
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (PathTooLongException) { }
        }
        return null;
    }

    private static string Trim(string text)
    {
        var s = text.Trim();
        while (true)
        {
            int before = s.Length;
            s = s.TrimStart(Leading.ToCharArray());
            // A closing bracket belongs to the link when it has a matching opening one: wiki/Tetris_(game)
            while (s.Length > 0 && Trailing.Contains(s[^1]))
            {
                char c = s[^1];
                if (c == ')' && s.Count(ch => ch == '(') >= s.Count(ch => ch == ')')) break;
                if (c == ']' && s.Count(ch => ch == '[') >= s.Count(ch => ch == ']')) break;
                s = s[..^1];
            }
            if (s.Length == before) return s;
        }
    }
}

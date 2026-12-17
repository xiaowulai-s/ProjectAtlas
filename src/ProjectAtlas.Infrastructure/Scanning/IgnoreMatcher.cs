using System.Text.RegularExpressions;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.Infrastructure.Scanning;

public sealed class IgnoreMatcher
{
    private readonly IReadOnlyList<IgnoreRule> _rules;
    private readonly Guid? _rootId;
    private readonly string _projectRelativeRoot;

    public IgnoreMatcher(
        IEnumerable<IgnoreRule> rules,
        Guid? rootId = null,
        string projectRelativeRoot = "")
    {
        _rootId = rootId;
        _projectRelativeRoot = Normalize(projectRelativeRoot);
        _rules = rules
            .Where(rule => rule.IsEnabled)
            .Where(rule => rule.RootId is null || rule.RootId == rootId)
            .ToList();
    }

    public bool IsIgnored(string relativePath, bool isDirectory)
    {
        var normalized = Normalize(relativePath);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var rootRelativePath = _projectRelativeRoot.Length == 0
            ? normalized
            : _projectRelativeRoot + "/" + normalized;

        var ignored = false;
        foreach (var rule in _rules)
        {
            var pattern = rule.Pattern.Trim();
            if (pattern.Length == 0)
            {
                continue;
            }

            var negate = pattern.StartsWith('!');
            if (negate)
            {
                pattern = pattern[1..];
            }

            if (Matches(pattern, normalized, rootRelativePath, isDirectory))
            {
                ignored = !negate;
            }
        }

        return ignored;
    }

    private static bool Matches(
        string pattern,
        string relativePath,
        string rootRelativePath,
        bool isDirectory)
    {
        pattern = Normalize(pattern).Trim('/');
        if (pattern.Length == 0)
        {
            return false;
        }

        if (pattern.Contains('/'))
        {
            return GlobMatch(pattern, rootRelativePath) ||
                   rootRelativePath.StartsWith(pattern + "/", StringComparison.OrdinalIgnoreCase);
        }

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (GlobMatch(pattern, segment))
            {
                return true;
            }
        }

        return !isDirectory && GlobMatch(pattern, segments[^1]);
    }

    private static bool GlobMatch(string pattern, string value)
    {
        var expression = "^" + Regex.Escape(pattern)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal) + "$";

        return Regex.IsMatch(
            value,
            expression,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(250));
    }

    private static string Normalize(string path) =>
        path.Replace('\\', '/').Trim('/');
}

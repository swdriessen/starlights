using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Starlights.Cli.Scan;

/// <summary>Checks relative Markdown links and heading fragments using GitHub-style anchors.</summary>
internal static partial class MarkdownLinks
{
    private static readonly string[] _agentWorkflowPrefixes =
        [".agents/", ".github/", "docs/agentic-workflow/", "AGENTS.md"];

    [GeneratedRegex(@"!?\[(?:[^\[\]]|\[[^\]]*\])*\]\((?:<(?<target>[^>]+)>|(?<target>[^)\s]+))(?:\s+""[^""]*"")?\)")]
    private static partial Regex InlineLink();

    [GeneratedRegex(@"^\s{0,3}\[[^\]]+\]:\s*<?(?<target>[^>\s]+)>?")]
    private static partial Regex ReferenceDefinition();

    [GeneratedRegex(@"^\s{0,3}(?<marks>#{1,6})\s+(?<text>.*?)\s*#*\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"<a\s+(?:name|id)=""(?<id>[^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlAnchor();

    [GeneratedRegex(@"`[^`]*`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex LinkText();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:")]
    private static partial Regex Scheme();

    internal static IEnumerable<ScanSignal> Signals(string root, IEnumerable<string> trackedFiles)
    {
        var anchorCache = new Dictionary<string, HashSet<string>?>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in trackedFiles.Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
        {
            var fullPath = Path.Combine(root, file);
            if (!File.Exists(fullPath))
            {
                continue;
            }
            foreach (var link in Extract(File.ReadAllLines(fullPath)))
            {
                var problem = Check(root, fullPath, link.Target, anchorCache);
                if (problem is not null)
                {
                    yield return new ScanSignal(TopicFor(file), "broken-link", $"{file}:{link.Line}", 1, $"{link.Target}: {problem}");
                }
            }
        }
    }

    internal static string TopicFor(string file)
    {
        return _agentWorkflowPrefixes.Any(prefix => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            ? ScanTopics.AgentWorkflowDocs
            : ScanTopics.Documentation;
    }

    internal static IEnumerable<MarkdownLink> Extract(IReadOnlyList<string> lines)
    {
        string? fence = null;
        for (var index = 0; index < lines.Count; index++)
        {
            var trimmed = lines[index].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                var marker = trimmed[..3];
                fence = fence is null ? marker : fence == marker ? null : fence;
                continue;
            }
            if (fence is not null)
            {
                continue;
            }
            var text = CodeSpan().Replace(lines[index], "");
            foreach (Match match in InlineLink().Matches(text))
            {
                yield return new MarkdownLink(index + 1, match.Groups["target"].Value);
            }
            var definition = ReferenceDefinition().Match(text);
            if (definition.Success)
            {
                yield return new MarkdownLink(index + 1, definition.Groups["target"].Value);
            }
        }
    }

    internal static HashSet<string> Anchors(IReadOnlyList<string> lines)
    {
        var anchors = new HashSet<string>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        string? fence = null;
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                var marker = trimmed[..3];
                fence = fence is null ? marker : fence == marker ? null : fence;
                continue;
            }
            if (fence is not null)
            {
                continue;
            }
            foreach (Match html in HtmlAnchor().Matches(line))
            {
                anchors.Add(html.Groups["id"].Value);
            }
            var heading = Heading().Match(line);
            if (!heading.Success)
            {
                continue;
            }
            var slug = Slug(heading.Groups["text"].Value);
            var seen = counts.GetValueOrDefault(slug);
            counts[slug] = seen + 1;
            anchors.Add(seen == 0 ? slug : $"{slug}-{seen}");
        }
        return anchors;
    }

    internal static string Slug(string heading)
    {
        var text = LinkText().Replace(heading, "${text}").Trim().ToLowerInvariant();
        var slug = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character == ' ')
            {
                slug.Append('-');
            }
            else if (character is '-' or '_' || char.IsLetterOrDigit(character)
                || CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark)
            {
                slug.Append(character);
            }
        }
        return slug.ToString();
    }

    private static bool HasExactCase(string root, string path)
    {
        var relative = Path.GetRelativePath(root, Path.TrimEndingDirectorySeparator(path));
        if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            return true;
        }
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar))
        {
            var entry = Directory.EnumerateFileSystemEntries(current)
                .FirstOrDefault(candidate => string.Equals(Path.GetFileName(candidate), segment, StringComparison.OrdinalIgnoreCase));
            if (entry is null || Path.GetFileName(entry) != segment)
            {
                return false;
            }
            current = entry;
        }
        return true;
    }

    private static string? Check(string root, string sourcePath, string target, Dictionary<string, HashSet<string>?> anchorCache)
    {
        if (Scheme().IsMatch(target) || target.StartsWith("//", StringComparison.Ordinal)
            || target.Contains(".agent-work/", StringComparison.OrdinalIgnoreCase))
        {
            // .agent-work/ holds Git-ignored local records that historical documents intentionally reference.
            return null;
        }
        var hash = target.IndexOf('#');
        var pathPart = Uri.UnescapeDataString(hash < 0 ? target : target[..hash]);
        var fragment = hash < 0 ? null : Uri.UnescapeDataString(target[(hash + 1)..]);
        var query = pathPart.IndexOf('?');
        if (query >= 0)
        {
            pathPart = pathPart[..query];
        }

        var resolved = pathPart.Length == 0
            ? sourcePath
            : Path.GetFullPath(pathPart.StartsWith('/') ? Path.Combine(root, pathPart.TrimStart('/')) : Path.Combine(Path.GetDirectoryName(sourcePath)!, pathPart));
        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            return "target does not exist";
        }
        if (!HasExactCase(root, resolved))
        {
            return "target path case differs from the file system and breaks on case-sensitive hosts";
        }
        if (string.IsNullOrEmpty(fragment) || !resolved.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !File.Exists(resolved))
        {
            return null;
        }
        if (!anchorCache.TryGetValue(resolved, out var anchors))
        {
            anchors = Anchors(File.ReadAllLines(resolved));
            anchorCache[resolved] = anchors;
        }
        return anchors!.Contains(fragment) || anchors.Contains(fragment.ToLowerInvariant()) ? null : "heading anchor does not exist";
    }
}

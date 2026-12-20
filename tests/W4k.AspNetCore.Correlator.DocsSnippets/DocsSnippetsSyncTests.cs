using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace W4k.AspNetCore.Correlator.DocsSnippets;

public class DocsSnippetsSyncTests
{
    private static readonly string[] MarkdownFiles =
    [
        "README.md",
        Path.Combine("docs", "configuration.md"),
        Path.Combine("docs", "registration.md"),
    ];

    private static readonly Regex SnippetTagRegex = new(
        @"^<!--\s*snippet:\s*(?<id>[a-zA-Z0-9_-]+)\s*-->$",
        RegexOptions.Compiled);

    private static readonly Regex RegionStartRegex = new(
        @"^\s*#region\s+(?<id>[a-zA-Z0-9_-]+)\s*$",
        RegexOptions.Compiled);

    private static readonly Regex RegionEndRegex = new(
        @"^\s*#endregion\s*$",
        RegexOptions.Compiled);

    [Test]
    public async Task AllMarkdownCSharpSnippets_MatchCompiledRegions()
    {
        var repoRoot = FindRepositoryRoot();
        var regions = LoadSnippetRegions(Path.Combine(repoRoot, "tests", "W4k.AspNetCore.Correlator.DocsSnippets", "Snippets"));
        var referencedIds = new HashSet<string>(StringComparer.Ordinal);
        var errors = new List<string>();

        foreach (var relativePath in MarkdownFiles)
        {
            var fullPath = Path.Combine(repoRoot, relativePath);
            var lines = NormalizeNewlines(await File.ReadAllTextAsync(fullPath)).Split('\n');

            for (var i = 0; i < lines.Length; i++)
            {
                if (!string.Equals(lines[i].Trim(), "```csharp", StringComparison.Ordinal))
                {
                    continue;
                }

                // Require <!-- snippet: <id> --> immediately before the fenced block
                if (i == 0)
                {
                    errors.Add($"{relativePath}:{i + 1}: C# code block is missing preceding '<!-- snippet: <id> -->' tag.");
                    continue;
                }

                var tagMatch = SnippetTagRegex.Match(lines[i - 1].Trim());
                if (!tagMatch.Success)
                {
                    errors.Add($"{relativePath}:{i + 1}: C# code block is missing preceding '<!-- snippet: <id> -->' tag.");
                    continue;
                }

                var snippetId = tagMatch.Groups["id"].Value;
                referencedIds.Add(snippetId);

                var endIndex = i + 1;
                while (endIndex < lines.Length && !string.Equals(lines[endIndex].Trim(), "```", StringComparison.Ordinal))
                {
                    endIndex++;
                }

                var markdownContent = string.Join('\n', lines[(i + 1)..endIndex]);

                if (!regions.TryGetValue(snippetId, out var regionContent))
                {
                    errors.Add($"{relativePath}:{i + 1}: Snippet '{snippetId}' has no matching #region in Snippets/*.cs.");
                }
                else if (!string.Equals(markdownContent, regionContent, StringComparison.Ordinal))
                {
                    errors.Add(
                        $"{relativePath}:{i + 1}: Snippet '{snippetId}' does not match #region.\n"
                        + $"--- markdown ---\n{markdownContent}\n"
                        + $"--- region ---\n{regionContent}\n"
                        + "----------------");
                }

                i = endIndex;
            }
        }

        foreach (var orphan in regions.Keys.Except(referencedIds, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal))
        {
            errors.Add($"Orphaned #region '{orphan}' in Snippets/*.cs is not referenced by any markdown file.");
        }

        await Assert.That(errors).IsEmpty();
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "W4k.AspNetCore.Correlator.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root containing W4k.AspNetCore.Correlator.sln.");
    }

    private static Dictionary<string, string> LoadSnippetRegions(string snippetsDirectory)
    {
        var regions = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var file in Directory.GetFiles(snippetsDirectory, "*.cs", SearchOption.AllDirectories))
        {
            var lines = NormalizeNewlines(File.ReadAllText(file)).Split('\n');
            string? currentId = null;
            var currentLines = new List<string>();

            foreach (var line in lines)
            {
                if (currentId is null)
                {
                    var startMatch = RegionStartRegex.Match(line);
                    if (startMatch.Success)
                    {
                        currentId = startMatch.Groups["id"].Value;
                        currentLines.Clear();
                    }
                }
                else if (RegionEndRegex.IsMatch(line))
                {
                    if (!regions.TryAdd(currentId, Dedent(currentLines)))
                    {
                        throw new InvalidOperationException($"Duplicate snippet region '{currentId}' found in '{file}'.");
                    }

                    currentId = null;
                    currentLines.Clear();
                }
                else
                {
                    currentLines.Add(line);
                }
            }

            if (currentId is not null)
            {
                throw new InvalidOperationException($"Unclosed #region '{currentId}' in '{file}'.");
            }
        }

        return regions;
    }

    private static string Dedent(List<string> lines)
    {
        var nonEmptyLines = lines.Where(l => l.Length > 0).ToList();
        if (nonEmptyLines.Count == 0)
        {
            return string.Empty;
        }

        var minIndent = nonEmptyLines.Min(l => l.Length - l.TrimStart(' ').Length);
        return string.Join('\n', lines.Select(l => l.Length >= minIndent ? l[minIndent..] : l));
    }

    private static string NormalizeNewlines(string content) =>
        content.Replace("\r\n", "\n", StringComparison.Ordinal);
}

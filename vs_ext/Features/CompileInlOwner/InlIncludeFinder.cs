using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Represents a source or header file collected from Visual Studio projects or workspace directories.
    /// </summary>
    public sealed class SourceFileEntry
    {
        public SourceFileEntry(string filePath, string projectName, bool isSameProject)
        {
            FilePath = Path.GetFullPath(filePath);
            ProjectName = projectName ?? string.Empty;
            IsSameProject = isSameProject;
        }

        public string FilePath { get; }
        public string ProjectName { get; }
        public bool IsSameProject { get; }
    }

    /// <summary>
    /// Represents a .cpp translation unit that directly or indirectly includes the target .inl file.
    /// </summary>
    public sealed class InlOwnerCandidate
    {
        public InlOwnerCandidate(
            string cppFilePath,
            string projectName,
            bool isSameProject,
            IReadOnlyList<string> includeChain)
        {
            CppFilePath = cppFilePath;
            ProjectName = projectName ?? string.Empty;
            IsSameProject = isSameProject;
            IncludeChain = includeChain ?? Array.Empty<string>();
        }

        public string CppFilePath { get; }
        public string ProjectName { get; }
        public bool IsSameProject { get; }

        /// <summary>
        /// Intermediate header/inl file paths from the .cpp to the target .inl (empty for direct includes).
        /// </summary>
        public IReadOnlyList<string> IncludeChain { get; }

        public bool IsDirectInclude => IncludeChain.Count == 0;

        public string FileName => Path.GetFileName(CppFilePath);

        public string IncludeDescription
        {
            get
            {
                if (IsDirectInclude)
                {
                    return "直接 include";
                }

                var names = IncludeChain.Select(Path.GetFileName);
                return "経由: " + string.Join(" -> ", names);
            }
        }
    }

    /// <summary>
    /// Finds C++ translation units (.cpp, .cc, .cxx, etc.) that directly or indirectly #include a given .inl file.
    /// </summary>
    public sealed class InlIncludeFinder
    {
        private const int DefaultMaxDepth = 6;

        private static readonly HashSet<string> CppExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cpp", ".cc", ".cxx", ".c++", ".cp", ".ixx", ".cppm"
        };

        private static readonly HashSet<string> HeaderExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".h", ".hpp", ".hh", ".hxx", ".h++", ".inl", ".ipp", ".tpp", ".inc"
        };

        private static readonly Regex IncludeRegex = new Regex(
            @"^\s*#\s*include\s*[""<]([^"">]+)["">]",
            RegexOptions.Multiline | RegexOptions.Compiled);

        public static bool IsInlFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            var ext = Path.GetExtension(filePath);
            return string.Equals(ext, ".inl", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsCppFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            return CppExtensions.Contains(Path.GetExtension(filePath));
        }

        public static bool IsSearchableFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            var ext = Path.GetExtension(filePath);
            return CppExtensions.Contains(ext) || HeaderExtensions.Contains(ext);
        }

        /// <summary>
        /// Searches for all .cpp files that directly or indirectly include <paramref name="targetInlPath"/>.
        /// </summary>
        public IReadOnlyList<InlOwnerCandidate> FindOwners(
            string targetInlPath,
            IEnumerable<SourceFileEntry> candidateFiles,
            IReadOnlyList<string> additionalIncludeDirs = null,
            int maxDepth = DefaultMaxDepth)
        {
            if (string.IsNullOrWhiteSpace(targetInlPath))
            {
                throw new ArgumentException("Target .inl path is required.", nameof(targetInlPath));
            }

            if (candidateFiles == null)
            {
                throw new ArgumentNullException(nameof(candidateFiles));
            }

            var fullTargetPath = Path.GetFullPath(targetInlPath);
            var includeDirs = (additionalIncludeDirs ?? Array.Empty<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Deduplicate candidate files, preferring IsSameProject == true
            var entryByPath = new Dictionary<string, SourceFileEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in candidateFiles)
            {
                if (entry == null || !IsSearchableFile(entry.FilePath) || !File.Exists(entry.FilePath))
                {
                    continue;
                }

                if (!entryByPath.TryGetValue(entry.FilePath, out var existing) ||
                    (!existing.IsSameProject && entry.IsSameProject))
                {
                    entryByPath[entry.FilePath] = entry;
                }
            }

            // Parse #include directives once per file and index by included file name for fast reverse lookup
            var includersByFileName = new Dictionary<string, List<IncludeEdge>>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entryByPath.Values)
            {
                var includes = ReadIncludesSafe(entry.FilePath);
                foreach (var directive in includes)
                {
                    var normalized = NormalizeIncludeDirective(directive);
                    if (string.IsNullOrEmpty(normalized))
                    {
                        continue;
                    }

                    var includedFileName = Path.GetFileName(normalized);
                    if (string.IsNullOrEmpty(includedFileName))
                    {
                        continue;
                    }

                    if (!includersByFileName.TryGetValue(includedFileName, out var list))
                    {
                        list = new List<IncludeEdge>();
                        includersByFileName[includedFileName] = list;
                    }

                    list.Add(new IncludeEdge(entry, normalized));
                }
            }

            // Reverse BFS starting from targetInlPath
            var results = new Dictionary<string, InlOwnerCandidate>(StringComparer.OrdinalIgnoreCase);
            var visitedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { fullTargetPath };
            var queue = new Queue<BfsNode>();
            queue.Enqueue(new BfsNode(fullTargetPath, Array.Empty<string>()));

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var currentFileName = Path.GetFileName(current.FilePath);
                if (string.IsNullOrEmpty(currentFileName) ||
                    !includersByFileName.TryGetValue(currentFileName, out var edges))
                {
                    continue;
                }

                foreach (var edge in edges)
                {
                    if (string.Equals(edge.Includer.FilePath, current.FilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!MatchesTarget(edge.Includer.FilePath, edge.NormalizedDirective, current.FilePath, includeDirs))
                    {
                        continue;
                    }

                    if (IsCppFile(edge.Includer.FilePath))
                    {
                        if (!results.ContainsKey(edge.Includer.FilePath))
                        {
                            results[edge.Includer.FilePath] = new InlOwnerCandidate(
                                edge.Includer.FilePath,
                                edge.Includer.ProjectName,
                                edge.Includer.IsSameProject,
                                current.ChainToTarget);
                        }
                    }
                    else if (current.ChainToTarget.Count < maxDepth && visitedTargets.Add(edge.Includer.FilePath))
                    {
                        var nextChain = new List<string>(current.ChainToTarget.Count + 1)
                        {
                            edge.Includer.FilePath
                        };
                        nextChain.AddRange(current.ChainToTarget);
                        queue.Enqueue(new BfsNode(edge.Includer.FilePath, nextChain));
                    }
                }
            }

            var targetBaseName = Path.GetFileNameWithoutExtension(fullTargetPath);

            return results.Values
                .OrderByDescending(c => c.IsSameProject)
                .ThenBy(c => c.IncludeChain.Count)
                .ThenByDescending(c => IsSameBaseName(c.CppFilePath, targetBaseName))
                .ThenBy(c => c.CppFilePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// Extracts #include paths from C/C++ source text while ignoring commented-out directives.
        /// </summary>
        public static IReadOnlyList<string> ExtractIncludes(string sourceText)
        {
            if (string.IsNullOrEmpty(sourceText))
            {
                return Array.Empty<string>();
            }

            var stripped = StripComments(sourceText);
            var matches = IncludeRegex.Matches(stripped);
            if (matches.Count == 0)
            {
                return Array.Empty<string>();
            }

            var results = new List<string>(matches.Count);
            foreach (Match match in matches)
            {
                var path = match.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(path))
                {
                    results.Add(path);
                }
            }

            return results;
        }

        private static bool MatchesTarget(
            string includerFilePath,
            string normalizedDirective,
            string targetFilePath,
            IReadOnlyList<string> includeDirs)
        {
            var includerDir = Path.GetDirectoryName(includerFilePath);

            // 1. Exact resolution relative to includer's directory
            if (!string.IsNullOrEmpty(includerDir))
            {
                var relativeCandidate = TryGetFullPath(Path.Combine(includerDir, normalizedDirective));
                if (relativeCandidate != null)
                {
                    if (string.Equals(relativeCandidate, targetFilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    // If a different real file exists at the exact relative path, this #include refers to that file, not targetFilePath.
                    if (File.Exists(relativeCandidate))
                    {
                        return false;
                    }
                }
            }

            // 2. Exact resolution against additional include directories
            foreach (var includeDir in includeDirs)
            {
                var dirCandidate = TryGetFullPath(Path.Combine(includeDir, normalizedDirective));
                if (dirCandidate != null)
                {
                    if (string.Equals(dirCandidate, targetFilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    if (File.Exists(dirCandidate))
                    {
                        return false;
                    }
                }
            }

            // 3. Path suffix match (handles unresolved macros or custom include roots)
            var suffix = Path.DirectorySeparatorChar + normalizedDirective.TrimStart(Path.DirectorySeparatorChar);
            if (targetFilePath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static string NormalizeIncludeDirective(string directive)
        {
            if (string.IsNullOrWhiteSpace(directive))
            {
                return string.Empty;
            }

            var normalized = directive.Trim().Replace('/', Path.DirectorySeparatorChar);
            while (normalized.StartsWith("." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                normalized = normalized.Substring(2);
            }

            return normalized;
        }

        private static bool IsSameBaseName(string cppFilePath, string targetBaseName)
        {
            var cppBaseName = Path.GetFileNameWithoutExtension(cppFilePath);
            return string.Equals(cppBaseName, targetBaseName, StringComparison.OrdinalIgnoreCase);
        }

        private static IReadOnlyList<string> ReadIncludesSafe(string filePath)
        {
            try
            {
                var text = File.ReadAllText(filePath);
                return ExtractIncludes(text);
            }
            catch
            {
                return Array.Empty<string>();
            }
        }

        private static string TryGetFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Strips C/C++ line comments (//) and block comments (/* ... */) while preserving newlines.
        /// </summary>
        private static string StripComments(string text)
        {
            var sb = new StringBuilder(text.Length);
            var inLineComment = false;
            var inBlockComment = false;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                var next = i + 1 < text.Length ? text[i + 1] : '\0';

                if (inLineComment)
                {
                    if (c == '\r' || c == '\n')
                    {
                        inLineComment = false;
                        sb.Append(c);
                    }
                    continue;
                }

                if (inBlockComment)
                {
                    if (c == '*' && next == '/')
                    {
                        inBlockComment = false;
                        i++;
                    }
                    else if (c == '\r' || c == '\n')
                    {
                        sb.Append(c);
                    }
                    continue;
                }

                if (c == '/' && next == '/')
                {
                    inLineComment = true;
                    i++;
                    continue;
                }

                if (c == '/' && next == '*')
                {
                    inBlockComment = true;
                    i++;
                    continue;
                }

                sb.Append(c);
            }

            return sb.ToString();
        }

        private sealed class IncludeEdge
        {
            public IncludeEdge(SourceFileEntry includer, string normalizedDirective)
            {
                Includer = includer;
                NormalizedDirective = normalizedDirective;
            }

            public SourceFileEntry Includer { get; }
            public string NormalizedDirective { get; }
        }

        private sealed class BfsNode
        {
            public BfsNode(string filePath, IReadOnlyList<string> chainToTarget)
            {
                FilePath = filePath;
                ChainToTarget = chainToTarget;
            }

            public string FilePath { get; }
            public IReadOnlyList<string> ChainToTarget { get; }
        }
    }
}

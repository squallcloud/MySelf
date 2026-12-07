using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CompileExtension.Features.CompileInlOwner.Analysis
{
    /// <summary>
    /// Reverse include dependency graph indexed by included file name for fast owner .cpp lookup.
    /// </summary>
    public sealed class IncludeGraph
    {
        public const int DefaultMaxDepth = 6;

        private readonly Dictionary<string, List<IncludeEdge>> includersByFileName;

        private IncludeGraph(Dictionary<string, List<IncludeEdge>> includersByFileName, int edgeCount)
        {
            this.includersByFileName = includersByFileName;
            EdgeCount = edgeCount;
        }

        public int EdgeCount { get; }

        /// <summary>
        /// Builds a reverse include graph from parsed #include directives per source file.
        /// </summary>
        public static IncludeGraph Build(
            IReadOnlyList<SourceFileEntry> sourceFiles,
            IReadOnlyDictionary<string, IReadOnlyList<string>> parsedIncludesByFile)
        {
            if (sourceFiles == null)
            {
                throw new ArgumentNullException(nameof(sourceFiles));
            }

            if (parsedIncludesByFile == null)
            {
                throw new ArgumentNullException(nameof(parsedIncludesByFile));
            }

            var includersByFileName = new Dictionary<string, List<IncludeEdge>>(StringComparer.OrdinalIgnoreCase);
            var edgeCount = 0;

            foreach (var entry in sourceFiles)
            {
                if (entry == null || !parsedIncludesByFile.TryGetValue(entry.FilePath, out var includes))
                {
                    continue;
                }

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
                    edgeCount++;
                }
            }

            return new IncludeGraph(includersByFileName, edgeCount);
        }

        /// <summary>
        /// Finds all .cpp translation units that directly or indirectly include <paramref name="targetInlPath"/>,
        /// ordered by relevance (same project, shortest include chain, matching base name, path).
        /// </summary>
        public IReadOnlyList<InlOwnerCandidate> FindOwners(
            string targetInlPath,
            IReadOnlyList<string> additionalIncludeDirs = null,
            int maxDepth = DefaultMaxDepth)
        {
            if (string.IsNullOrWhiteSpace(targetInlPath))
            {
                throw new ArgumentException("Target .inl path is required.", nameof(targetInlPath));
            }

            var fullTargetPath = Path.GetFullPath(targetInlPath);
            var includeDirs = (additionalIncludeDirs ?? Array.Empty<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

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

                    if (SourceFileClassifier.IsCppFile(edge.Includer.FilePath))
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

        public static string NormalizeIncludeDirective(string directive)
        {
            if (string.IsNullOrWhiteSpace(directive))
            {
                return string.Empty;
            }

            var sep = Path.DirectorySeparatorChar;
            var normalized = directive.Trim().Replace('/', sep);

            // Collapse consecutive separators (e.g., "dir//file.inl" -> "dir\file.inl")
            var doubleSep = new string(sep, 2);
            while (normalized.IndexOf(doubleSep, StringComparison.Ordinal) >= 0)
            {
                normalized = normalized.Replace(doubleSep, sep.ToString());
            }

            while (normalized.StartsWith("." + sep, StringComparison.Ordinal))
            {
                normalized = normalized.Substring(2);
            }

            return normalized;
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
            return targetFilePath.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSameBaseName(string cppFilePath, string targetBaseName)
        {
            var cppBaseName = Path.GetFileNameWithoutExtension(cppFilePath);
            return string.Equals(cppBaseName, targetBaseName, StringComparison.OrdinalIgnoreCase);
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

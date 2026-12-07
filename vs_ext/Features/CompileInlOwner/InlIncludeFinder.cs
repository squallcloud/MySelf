using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompileExtension.Features.CompileInlOwner.Analysis;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Facade over <see cref="IncludeParser"/> and <see cref="IncludeGraph"/> for convenient
    /// standalone invocation and unit testing.
    /// </summary>
    public sealed class InlIncludeFinder
    {
        public static bool IsInlFile(string filePath) => SourceFileClassifier.IsInlFile(filePath);

        public static bool IsCppFile(string filePath) => SourceFileClassifier.IsCppFile(filePath);

        public static bool IsSearchableFile(string filePath) => SourceFileClassifier.IsSearchableFile(filePath);

        public static IReadOnlyList<string> ExtractIncludes(string sourceText) =>
            IncludeParser.ExtractIncludes(sourceText);

        public IReadOnlyList<InlOwnerCandidate> FindOwners(
            string targetInlPath,
            IEnumerable<SourceFileEntry> candidateFiles,
            IReadOnlyList<string> additionalIncludeDirs = null,
            int maxDepth = IncludeGraph.DefaultMaxDepth)
        {
            if (candidateFiles == null)
            {
                throw new ArgumentNullException(nameof(candidateFiles));
            }

            var deduplicated = DeduplicateSourceFiles(candidateFiles);
            var parsedIncludes = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in deduplicated)
            {
                parsedIncludes[entry.FilePath] = IncludeParser.ReadIncludesSafe(entry.FilePath);
            }

            var graph = IncludeGraph.Build(deduplicated, parsedIncludes);
            return graph.FindOwners(targetInlPath, additionalIncludeDirs, maxDepth);
        }

        public static IReadOnlyList<SourceFileEntry> DeduplicateSourceFiles(IEnumerable<SourceFileEntry> candidateFiles)
        {
            var entryByPath = new Dictionary<string, SourceFileEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in candidateFiles)
            {
                if (entry == null || !SourceFileClassifier.IsSearchableFile(entry.FilePath) || !File.Exists(entry.FilePath))
                {
                    continue;
                }

                if (!entryByPath.TryGetValue(entry.FilePath, out var existing) ||
                    (!existing.IsSameProject && entry.IsSameProject))
                {
                    entryByPath[entry.FilePath] = entry;
                }
            }

            return entryByPath.Values.ToList();
        }
    }
}

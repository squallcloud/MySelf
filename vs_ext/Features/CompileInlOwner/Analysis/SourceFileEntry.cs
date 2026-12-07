using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Classifies C/C++ source, header, and .inl file extensions.
    /// </summary>
    public static class SourceFileClassifier
    {
        private static readonly HashSet<string> CppExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cpp", ".cc", ".cxx", ".c++", ".cp", ".ixx", ".cppm"
        };

        private static readonly HashSet<string> HeaderExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".h", ".hpp", ".hh", ".hxx", ".h++", ".inl", ".ipp", ".tpp", ".inc"
        };

        public static bool IsInlFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return false;
            }

            return string.Equals(Path.GetExtension(filePath), ".inl", StringComparison.OrdinalIgnoreCase);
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
    }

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
    /// Records the compilation invocation result for a single .cpp file.
    /// </summary>
    public sealed class CompileItemResult
    {
        public CompileItemResult(string cppFilePath, bool succeeded)
        {
            CppFilePath = cppFilePath;
            Succeeded = succeeded;
        }

        public string CppFilePath { get; }
        public bool Succeeded { get; }
    }
}

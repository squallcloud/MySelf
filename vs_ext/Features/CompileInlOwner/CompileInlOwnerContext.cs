using System;
using System.Collections.Generic;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core;
using CompileExtension.Features.CompileInlOwner.Analysis;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Shared context flowing through the 9-step CompileInlOwner pipeline.
    /// Each step populates its corresponding output properties for downstream steps.
    /// </summary>
    internal sealed class CompileInlOwnerContext
    {
        public CompileInlOwnerContext(AsyncPackage package, DTE2 dte, OutputPaneLogger logger)
        {
            Package = package ?? throw new ArgumentNullException(nameof(package));
            Dte = dte ?? throw new ArgumentNullException(nameof(dte));
            Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        // Runtime services
        public AsyncPackage Package { get; }
        public DTE2 Dte { get; }
        public OutputPaneLogger Logger { get; }

        // Step 1 output: target .inl file
        public string TargetInlPath { get; set; }

        // Step 2 output: solution projects & include directories
        public string ActiveProjectUniqueName { get; set; }
        public IReadOnlyList<Project> SolutionProjects { get; set; } = Array.Empty<Project>();
        public IReadOnlyList<string> IncludeDirectories { get; set; } = Array.Empty<string>();

        // Step 3 output: deduplicated searchable source/header files
        public IReadOnlyList<SourceFileEntry> SourceFiles { get; set; } = Array.Empty<SourceFileEntry>();

        // Step 4 output: parsed #include directives per source file
        public IReadOnlyDictionary<string, IReadOnlyList<string>> ParsedIncludesByFile { get; set; } =
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        // Step 5 output: reverse include dependency graph
        public IncludeGraph IncludeGraph { get; set; }

        // Step 6 output: ranked .cpp owner candidates
        public IReadOnlyList<InlOwnerCandidate> OwnerCandidates { get; set; } = Array.Empty<InlOwnerCandidate>();

        // Step 7 output: final selected .cpp paths to compile
        public IReadOnlyList<string> SelectedCppPaths { get; set; } = Array.Empty<string>();

        // Step 9 output: compile invocation results
        public IReadOnlyList<CompileItemResult> CompileResults { get; set; } = Array.Empty<CompileItemResult>();
    }
}

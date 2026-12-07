using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core.Pipeline;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 3: Enumerates searchable C/C++ source and header files across projects and directories,
    /// then deduplicates them (preferring entries belonging to the active project).
    /// </summary>
    internal sealed class EnumerateSourceFilesStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "EnumerateSourceFiles";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var rawFiles = new List<SourceFileEntry>();
            var directoriesToScan = new List<(string Dir, string ProjectName, bool IsSameProject)>();

            foreach (var project in context.SolutionProjects)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var projName = DteProjectHelper.GetProjectNameSafe(project);
                var isSameProject = !string.IsNullOrEmpty(context.ActiveProjectUniqueName) &&
                    string.Equals(DteProjectHelper.GetProjectUniqueNameSafe(project), context.ActiveProjectUniqueName, StringComparison.OrdinalIgnoreCase);

                CollectProjectItems(project.ProjectItems, projName, isSameProject, rawFiles);

                var projectDir = DteProjectHelper.GetProjectDirectorySafe(project);
                if (!string.IsNullOrEmpty(projectDir) && Directory.Exists(projectDir))
                {
                    directoriesToScan.Add((projectDir, projName, isSameProject));
                }
            }

            // Fallback for Open Folder / standalone files without a loaded project
            if (rawFiles.Count == 0 && directoriesToScan.Count == 0 && !string.IsNullOrEmpty(context.TargetInlPath))
            {
                var rootDir = DteProjectHelper.TryGetSolutionDirectory(context.Dte) ?? Path.GetDirectoryName(context.TargetInlPath);
                if (!string.IsNullOrEmpty(rootDir) && Directory.Exists(rootDir))
                {
                    directoriesToScan.Add((rootDir, Path.GetFileName(rootDir), true));
                }
            }

            // Scan filesystem directories and deduplicate off the UI thread
            context.SourceFiles = await Task.Run(() =>
            {
                foreach (var (dir, projName, isSameProject) in directoriesToScan)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    CollectDirectoryFiles(dir, projName, isSameProject, rawFiles);
                }

                return InlIncludeFinder.DeduplicateSourceFiles(rawFiles);
            }, cancellationToken);

            return PipelineOutcome.Continue;
        }

        private static void CollectProjectItems(
            ProjectItems items,
            string projectName,
            bool isSameProject,
            List<SourceFileEntry> output)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (items == null)
            {
                return;
            }

            foreach (ProjectItem item in items)
            {
                try
                {
                    short fileCount = item.FileCount;
                    for (short i = 1; i <= fileCount; i++)
                    {
                        var path = item.FileNames[i];
                        if (!string.IsNullOrEmpty(path) &&
                            SourceFileClassifier.IsSearchableFile(path) &&
                            File.Exists(path))
                        {
                            output.Add(new SourceFileEntry(path, projectName, isSameProject));
                        }
                    }

                    if (item.ProjectItems != null && item.ProjectItems.Count > 0)
                    {
                        CollectProjectItems(item.ProjectItems, projectName, isSameProject, output);
                    }
                }
                catch
                {
                    // Skip virtual or inaccessible project items
                }
            }
        }

        private static void CollectDirectoryFiles(
            string rootDirectory,
            string projectName,
            bool isSameProject,
            List<SourceFileEntry> output)
        {
            var stack = new Stack<string>();
            stack.Push(rootDirectory);

            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                if (IsIgnoredDirectory(Path.GetFileName(dir)))
                {
                    continue;
                }

                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        if (SourceFileClassifier.IsSearchableFile(file))
                        {
                            output.Add(new SourceFileEntry(file, projectName, isSameProject));
                        }
                    }

                    foreach (var subDir in Directory.EnumerateDirectories(dir))
                    {
                        stack.Push(subDir);
                    }
                }
                catch
                {
                    // Ignore directories without read permissions
                }
            }
        }

        private static bool IsIgnoredDirectory(string directoryName)
        {
            if (string.IsNullOrEmpty(directoryName))
            {
                return false;
            }

            return string.Equals(directoryName, ".git", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, ".vs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "obj", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "Debug", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "Release", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "x64", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "x86", StringComparison.OrdinalIgnoreCase)
                || string.Equals(directoryName, "node_modules", StringComparison.OrdinalIgnoreCase);
        }
    }
}

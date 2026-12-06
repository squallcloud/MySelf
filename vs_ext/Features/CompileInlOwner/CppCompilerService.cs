using System;
using System.Collections.Generic;
using System.IO;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Collects C++ files from the active Visual Studio solution and compiles selected .cpp files.
    /// </summary>
    internal sealed class CppCompilerService
    {
        private readonly DTE2 dte;
        private readonly OutputPaneLogger logger;

        public CppCompilerService(DTE2 dte, OutputPaneLogger logger)
        {
            this.dte = dte ?? throw new ArgumentNullException(nameof(dte));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Collects searchable source/header files across the open solution (or directory fallback for Open Folder).
        /// </summary>
        public (IReadOnlyList<SourceFileEntry> Files, IReadOnlyList<string> IncludeDirs) CollectSearchScope(string activeInlPath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var files = new List<SourceFileEntry>();
            var includeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var activeProject = TryGetContainingProject(activeInlPath);
            var activeProjectUniqueName = GetProjectUniqueNameSafe(activeProject);

            var solutionProjects = GetAllSolutionProjects();
            foreach (var project in solutionProjects)
            {
                var projName = GetProjectNameSafe(project);
                var isSameProject = !string.IsNullOrEmpty(activeProjectUniqueName) &&
                    string.Equals(GetProjectUniqueNameSafe(project), activeProjectUniqueName, StringComparison.OrdinalIgnoreCase);

                CollectProjectItems(project.ProjectItems, projName, isSameProject, files);

                // Also scan the project directory for files not explicitly listed in .vcxproj (e.g., .inl / headers)
                var projectDir = GetProjectDirectorySafe(project);
                if (!string.IsNullOrEmpty(projectDir) && Directory.Exists(projectDir))
                {
                    includeDirs.Add(projectDir);
                    CollectDirectoryFiles(projectDir, projName, isSameProject, files);
                }

                foreach (var incDir in TryGetVcIncludeDirectories(project))
                {
                    includeDirs.Add(incDir);
                }
            }

            // Fallback for Open Folder / standalone file without a loaded .vcxproj
            if (files.Count == 0 && !string.IsNullOrEmpty(activeInlPath))
            {
                var rootDir = TryGetSolutionDirectory() ?? Path.GetDirectoryName(activeInlPath);
                if (!string.IsNullOrEmpty(rootDir) && Directory.Exists(rootDir))
                {
                    includeDirs.Add(rootDir);
                    CollectDirectoryFiles(rootDir, Path.GetFileName(rootDir), isSameProject: true, files);
                }
            }

            return (files, new List<string>(includeDirs));
        }

        /// <summary>
        /// Saves modified documents and compiles the specified .cpp files in order.
        /// </summary>
        public void CompileCppFiles(IReadOnlyList<string> cppFilePaths, string originalDocumentPath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (cppFilePaths == null || cppFilePaths.Count == 0)
            {
                return;
            }

            // Ensure edits in the .inl file (and related headers) are saved before compiling
            try
            {
                dte.Documents.SaveAll();
            }
            catch (Exception ex)
            {
                logger.Log($"SaveAll warning: {ex.Message}");
            }

            var compiledCount = 0;

            foreach (var cppPath in cppFilePaths)
            {
                var fileName = Path.GetFileName(cppPath);
                logger.Log($"Compiling: {cppPath}");

                // Wait for each compile to finish so the Build output pane is not cleared afterward
                if (TryCompileViaVcProjectEngine(cppPath, waitOnBuild: true))
                {
                    logger.LogToBuildPane($"[CompileExtension] Compiled: {fileName} ({cppPath})");
                    compiledCount++;
                    continue;
                }

                if (TryCompileViaBuildCommand(cppPath, originalDocumentPath))
                {
                    logger.LogToBuildPane($"[CompileExtension] Compiled: {fileName} ({cppPath})");
                    compiledCount++;
                    continue;
                }

                logger.Log($"Failed to invoke compiler for: {cppPath}");
                logger.LogToBuildPane($"[CompileExtension] Failed to compile: {fileName} ({cppPath})");
            }

            logger.Log($"Compile request finished ({compiledCount}/{cppFilePaths.Count}).");
        }

        private bool TryCompileViaVcProjectEngine(string cppFilePath, bool waitOnBuild)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var projectItem = dte.Solution?.FindProjectItem(cppFilePath);
                if (projectItem == null)
                {
                    return false;
                }

                dynamic vcFile = projectItem.Object;
                if (vcFile == null)
                {
                    return false;
                }

                var configName = GetActiveConfigurationName(projectItem.ContainingProject);
                if (string.IsNullOrEmpty(configName))
                {
                    return false;
                }

                dynamic fileConfigs = vcFile.FileConfigurations;
                if (fileConfigs == null)
                {
                    return false;
                }

                dynamic fileConfig = fileConfigs.Item(configName);
                if (fileConfig == null)
                {
                    return false;
                }

                fileConfig.Compile(false, waitOnBuild);
                return true;
            }
            catch (Exception ex)
            {
                logger.Log($"VCProjectEngine compile fallback for {Path.GetFileName(cppFilePath)}: {ex.Message}");
                return false;
            }
        }

        private bool TryCompileViaBuildCommand(string cppFilePath, string originalDocumentPath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var wasAlreadyOpen = IsDocumentOpen(cppFilePath);
                var window = dte.ItemOperations.OpenFile(cppFilePath);
                window?.Activate();

                dte.ExecuteCommand("Build.Compile");

                if (!wasAlreadyOpen &&
                    !string.IsNullOrEmpty(originalDocumentPath) &&
                    !string.Equals(cppFilePath, originalDocumentPath, StringComparison.OrdinalIgnoreCase))
                {
                    ActivateDocumentIfOpen(originalDocumentPath);
                }

                return true;
            }
            catch (Exception ex)
            {
                logger.Log($"Build.Compile failed for {Path.GetFileName(cppFilePath)}: {ex.Message}");
                return false;
            }
        }

        private string GetActiveConfigurationName(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var activeConfig = project?.ConfigurationManager?.ActiveConfiguration;
                if (activeConfig != null)
                {
                    return $"{activeConfig.ConfigurationName}|{activeConfig.PlatformName}";
                }
            }
            catch
            {
                // Ignore and fall back to solution build configuration
            }

            try
            {
                var solConfig = dte.Solution?.SolutionBuild?.ActiveConfiguration as SolutionConfiguration2;
                if (solConfig != null)
                {
                    return $"{solConfig.Name}|{solConfig.PlatformName}";
                }
            }
            catch
            {
                // Ignore
            }

            return null;
        }

        private Project TryGetContainingProject(string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                return dte.Solution?.FindProjectItem(filePath)?.ContainingProject;
            }
            catch
            {
                return null;
            }
        }

        private List<Project> GetAllSolutionProjects()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var result = new List<Project>();
            if (dte.Solution == null || !dte.Solution.IsOpen)
            {
                return result;
            }

            foreach (Project project in dte.Solution.Projects)
            {
                CollectProjectsRecursive(project, result);
            }

            return result;
        }

        private static void CollectProjectsRecursive(Project project, List<Project> result)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (project == null)
            {
                return;
            }

            if (string.Equals(project.Kind, ProjectKinds.vsProjectKindSolutionFolder, StringComparison.OrdinalIgnoreCase))
            {
                if (project.ProjectItems == null)
                {
                    return;
                }

                foreach (ProjectItem item in project.ProjectItems)
                {
                    if (item.SubProject != null)
                    {
                        CollectProjectsRecursive(item.SubProject, result);
                    }
                }
                return;
            }

            result.Add(project);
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
                            InlIncludeFinder.IsSearchableFile(path) &&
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
                var dirName = Path.GetFileName(dir);
                if (IsIgnoredDirectory(dirName))
                {
                    continue;
                }

                try
                {
                    foreach (var file in Directory.EnumerateFiles(dir))
                    {
                        if (InlIncludeFinder.IsSearchableFile(file))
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

        private IEnumerable<string> TryGetVcIncludeDirectories(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dirs = new List<string>();
            try
            {
                dynamic vcProject = project?.Object;
                if (vcProject == null)
                {
                    return dirs;
                }

                var configName = GetActiveConfigurationName(project);
                if (string.IsNullOrEmpty(configName))
                {
                    return dirs;
                }

                dynamic config = vcProject.Configurations?.Item(configName);
                if (config == null)
                {
                    return dirs;
                }

                dynamic clTool = config.Tools?.Item("VCCLCompilerTool");
                if (clTool == null)
                {
                    return dirs;
                }

                string rawIncludes = clTool.AdditionalIncludeDirectories;
                if (string.IsNullOrWhiteSpace(rawIncludes))
                {
                    return dirs;
                }

                string evaluated = config.Evaluate(rawIncludes);
                var projectDir = GetProjectDirectorySafe(project);

                foreach (var part in (evaluated ?? rawIncludes).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = part.Trim().Trim('"');
                    if (string.IsNullOrEmpty(trimmed) || trimmed.Contains("$("))
                    {
                        continue;
                    }

                    var fullPath = Path.IsPathRooted(trimmed)
                        ? trimmed
                        : (!string.IsNullOrEmpty(projectDir) ? Path.Combine(projectDir, trimmed) : trimmed);

                    if (Directory.Exists(fullPath))
                    {
                        dirs.Add(Path.GetFullPath(fullPath));
                    }
                }
            }
            catch
            {
                // Best-effort only
            }

            return dirs;
        }

        private bool IsDocumentOpen(string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                foreach (Document doc in dte.Documents)
                {
                    if (string.Equals(doc.FullName, filePath, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Ignore
            }

            return false;
        }

        private void ActivateDocumentIfOpen(string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                foreach (Document doc in dte.Documents)
                {
                    if (string.Equals(doc.FullName, filePath, StringComparison.OrdinalIgnoreCase))
                    {
                        doc.Activate();
                        return;
                    }
                }
            }
            catch
            {
                // Ignore
            }
        }

        private string TryGetSolutionDirectory()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var solPath = dte.Solution?.FullName;
                return string.IsNullOrEmpty(solPath) ? null : Path.GetDirectoryName(solPath);
            }
            catch
            {
                return null;
            }
        }

        private static string GetProjectNameSafe(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return project?.Name ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetProjectUniqueNameSafe(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return project?.UniqueName ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetProjectDirectorySafe(Project project)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var fullName = project?.FullName;
                return string.IsNullOrEmpty(fullName) ? null : Path.GetDirectoryName(fullName);
            }
            catch
            {
                return null;
            }
        }
    }
}

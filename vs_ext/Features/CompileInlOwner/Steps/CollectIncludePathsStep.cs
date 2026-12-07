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
    /// Step 2: Collects solution projects, identifies the owning project, and resolves include directories.
    /// </summary>
    internal sealed class CollectIncludePathsStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "CollectIncludePaths";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var activeProject = DteProjectHelper.TryGetContainingProject(context.Dte, context.TargetInlPath);
            context.ActiveProjectUniqueName = DteProjectHelper.GetProjectUniqueNameSafe(activeProject);

            var projects = DteProjectHelper.GetAllSolutionProjects(context.Dte);
            context.SolutionProjects = projects;

            var includeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var project in projects)
            {
                var projectDir = DteProjectHelper.GetProjectDirectorySafe(project);
                if (!string.IsNullOrEmpty(projectDir) && Directory.Exists(projectDir))
                {
                    includeDirs.Add(Path.GetFullPath(projectDir));
                }

                foreach (var incDir in TryGetVcIncludeDirectories(context, project))
                {
                    includeDirs.Add(incDir);
                }
            }

            if (projects.Count == 0 && !string.IsNullOrEmpty(context.TargetInlPath))
            {
                var rootDir = DteProjectHelper.TryGetSolutionDirectory(context.Dte) ?? Path.GetDirectoryName(context.TargetInlPath);
                if (!string.IsNullOrEmpty(rootDir) && Directory.Exists(rootDir))
                {
                    includeDirs.Add(Path.GetFullPath(rootDir));
                }
            }

            context.IncludeDirectories = new List<string>(includeDirs);
            return PipelineOutcome.Continue;
        }

        private static IEnumerable<string> TryGetVcIncludeDirectories(CompileInlOwnerContext context, Project project)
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

                var configName = DteProjectHelper.GetActiveConfigurationName(context.Dte, project);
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
                var projectDir = DteProjectHelper.GetProjectDirectorySafe(project);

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
    }
}

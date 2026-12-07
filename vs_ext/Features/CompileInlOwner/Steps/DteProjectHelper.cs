using System;
using System.Collections.Generic;
using System.IO;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Shared DTE/Solution inspection helpers used by UI-thread pipeline steps.
    /// </summary>
    internal static class DteProjectHelper
    {
        public static List<Project> GetAllSolutionProjects(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var result = new List<Project>();
            if (dte?.Solution == null || !dte.Solution.IsOpen)
            {
                return result;
            }

            foreach (Project project in dte.Solution.Projects)
            {
                CollectProjectsRecursive(project, result);
            }

            return result;
        }

        public static Project TryGetContainingProject(DTE2 dte, string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return dte?.Solution?.FindProjectItem(filePath)?.ContainingProject;
            }
            catch
            {
                return null;
            }
        }

        public static string GetActiveConfigurationName(DTE2 dte, Project project)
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
                // Fall back to solution build configuration
            }

            try
            {
                var solConfig = dte?.Solution?.SolutionBuild?.ActiveConfiguration as SolutionConfiguration2;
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

        public static string TryGetSolutionDirectory(DTE2 dte)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                var solPath = dte?.Solution?.FullName;
                return string.IsNullOrEmpty(solPath) ? null : Path.GetDirectoryName(solPath);
            }
            catch
            {
                return null;
            }
        }

        public static string GetProjectNameSafe(Project project)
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

        public static string GetProjectUniqueNameSafe(Project project)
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

        public static string GetProjectDirectorySafe(Project project)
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
    }
}

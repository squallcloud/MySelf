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
    /// Step 9: Compiles each selected .cpp file via VCProjectEngine (or Build.Compile fallback)
    /// and logs the compiled file names to the Visual Studio Build output pane.
    /// </summary>
    internal sealed class CompileCppsStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "CompileCpps";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var cppFilePaths = context.SelectedCppPaths;
            if (cppFilePaths == null || cppFilePaths.Count == 0)
            {
                return PipelineOutcome.Stop;
            }

            var results = new List<CompileItemResult>(cppFilePaths.Count);
            var compiledCount = 0;

            foreach (var cppPath in cppFilePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var fileName = Path.GetFileName(cppPath);
                context.Logger.Log($"Compiling: {cppPath}");

                // Wait for each compile to finish so the Build output pane is not cleared afterward
                var succeeded = TryCompileViaVcProjectEngine(context, cppPath, waitOnBuild: true)
                    || TryCompileViaBuildCommand(context, cppPath, context.TargetInlPath);

                results.Add(new CompileItemResult(cppPath, succeeded));

                if (succeeded)
                {
                    compiledCount++;
                    context.Logger.LogToBuildPane($"[CompileExtension] Compiled: {fileName} ({cppPath})");
                }
                else
                {
                    context.Logger.Log($"Failed to invoke compiler for: {cppPath}");
                    context.Logger.LogToBuildPane($"[CompileExtension] Failed to compile: {fileName} ({cppPath})");
                }
            }

            context.CompileResults = results;
            context.Logger.Log($"Compile request finished ({compiledCount}/{cppFilePaths.Count}).");
            return compiledCount > 0 ? PipelineOutcome.Continue : PipelineOutcome.Failed;
        }

        private static bool TryCompileViaVcProjectEngine(
            CompileInlOwnerContext context,
            string cppFilePath,
            bool waitOnBuild)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var projectItem = context.Dte.Solution?.FindProjectItem(cppFilePath);
                if (projectItem == null)
                {
                    return false;
                }

                dynamic vcFile = projectItem.Object;
                if (vcFile == null)
                {
                    return false;
                }

                var configName = DteProjectHelper.GetActiveConfigurationName(context.Dte, projectItem.ContainingProject);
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
                context.Logger.Log($"VCProjectEngine compile fallback for {Path.GetFileName(cppFilePath)}: {ex.Message}");
                return false;
            }
        }

        private static bool TryCompileViaBuildCommand(
            CompileInlOwnerContext context,
            string cppFilePath,
            string originalDocumentPath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            try
            {
                var wasAlreadyOpen = IsDocumentOpen(context, cppFilePath);
                var window = context.Dte.ItemOperations.OpenFile(cppFilePath);
                window?.Activate();

                context.Dte.ExecuteCommand("Build.Compile");

                if (!wasAlreadyOpen &&
                    !string.IsNullOrEmpty(originalDocumentPath) &&
                    !string.Equals(cppFilePath, originalDocumentPath, StringComparison.OrdinalIgnoreCase))
                {
                    ActivateDocumentIfOpen(context, originalDocumentPath);
                }

                return true;
            }
            catch (Exception ex)
            {
                context.Logger.Log($"Build.Compile failed for {Path.GetFileName(cppFilePath)}: {ex.Message}");
                return false;
            }
        }

        private static bool IsDocumentOpen(CompileInlOwnerContext context, string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                foreach (Document doc in context.Dte.Documents)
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

        private static void ActivateDocumentIfOpen(CompileInlOwnerContext context, string filePath)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                foreach (Document doc in context.Dte.Documents)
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
    }
}

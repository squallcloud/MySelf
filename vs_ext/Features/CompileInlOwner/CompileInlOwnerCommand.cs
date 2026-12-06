using System;
using System.Collections.Generic;
using System.ComponentModel.Design;
using System.IO;
using System.Linq;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using CompileExtension.Core;
using Task = System.Threading.Tasks.Task;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Handles the command that finds and compiles .cpp file(s) including the active .inl file.
    /// </summary>
    internal sealed class CompileInlOwnerCommand
    {
        private readonly AsyncPackage package;
        private readonly OutputPaneLogger logger;
        private readonly InlIncludeFinder finder = new InlIncludeFinder();

        public CompileInlOwnerCommand(
            AsyncPackage package,
            OleMenuCommandService commandService,
            OutputPaneLogger logger)
        {
            this.package = package ?? throw new ArgumentNullException(nameof(package));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));

            var commandId = new CommandID(PackageIds.CommandSet, PackageIds.CompileInlOwnerCommandId);
            var menuCommand = new OleMenuCommand(Execute, commandId);
            menuCommand.BeforeQueryStatus += BeforeQueryStatus;
            commandService.AddCommand(menuCommand);
        }

        private void BeforeQueryStatus(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            if (!(sender is OleMenuCommand command))
            {
                return;
            }

            var activePath = GetActiveDocumentPath();
            var isInl = InlIncludeFinder.IsInlFile(activePath);
            command.Visible = true;
            command.Enabled = isInl;
        }

        private void Execute(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dte = GetDte();
            if (dte == null)
            {
                return;
            }

            var activePath = GetActiveDocumentPath(dte);
            if (!InlIncludeFinder.IsInlFile(activePath))
            {
                ShowMessage("アクティブなドキュメントが .inl ファイルではありません。", OLEMSGICON.OLEMSGICON_INFO);
                return;
            }

            _ = package.JoinableTaskFactory.RunAsync(async () =>
            {
                await ExecuteAsync(dte, activePath);
            });
        }

        private async Task ExecuteAsync(DTE2 dte, string activeInlPath)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);

            var compilerService = new CppCompilerService(dte, logger);
            var (files, includeDirs) = compilerService.CollectSearchScope(activeInlPath);

            logger.Log($"Searching .cpp owners for: {activeInlPath} ({files.Count} files in scope)");

            // Perform file I/O and #include graph traversal off the UI thread
            var candidates = await System.Threading.Tasks.Task.Run(
                () => finder.FindOwners(activeInlPath, files, includeDirs),
                package.DisposalToken);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(package.DisposalToken);

            if (candidates.Count == 0)
            {
                var fileName = Path.GetFileName(activeInlPath);
                logger.Log($"No .cpp file found including: {activeInlPath}");
                ShowMessage(
                    $"{fileName} を include している .cpp ファイルが見つかりませんでした。",
                    OLEMSGICON.OLEMSGICON_WARNING);
                return;
            }

            IReadOnlyList<string> selectedPaths;
            if (candidates.Count == 1)
            {
                selectedPaths = new[] { candidates[0].CppFilePath };
            }
            else
            {
                var dialog = new SelectCppDialog(activeInlPath, candidates);
                var result = dialog.ShowModal();
                if (result != true || dialog.SelectedCppPaths.Count == 0)
                {
                    logger.Log("Compile .inl owner cancelled by user.");
                    return;
                }

                selectedPaths = dialog.SelectedCppPaths;
            }

            compilerService.CompileCppFiles(selectedPaths, activeInlPath);
        }

        private DTE2 GetDte()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Package.GetGlobalService(typeof(DTE)) as DTE2;
        }

        private string GetActiveDocumentPath(DTE2 dte = null)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                dte = dte ?? GetDte();
                return dte?.ActiveDocument?.FullName;
            }
            catch
            {
                return null;
            }
        }

        private void ShowMessage(string message, OLEMSGICON icon)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            VsShellUtilities.ShowMessageBox(
                package,
                message,
                "CompileExtension - Compile .inl Owner",
                icon,
                OLEMSGBUTTON.OLEMSGBUTTON_OK,
                OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
        }
    }
}

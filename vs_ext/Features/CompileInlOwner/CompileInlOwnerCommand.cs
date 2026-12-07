using System;
using System.ComponentModel.Design;
using EnvDTE;
using EnvDTE80;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core;
using CompileExtension.Core.Pipeline;
using CompileExtension.Features.CompileInlOwner.Steps;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Handles the command that finds and compiles .cpp file(s) including the active .inl file
    /// by running the 9-step compilation pipeline.
    /// </summary>
    internal sealed class CompileInlOwnerCommand
    {
        private readonly AsyncPackage package;
        private readonly OutputPaneLogger logger;
        private readonly PipelineRunner<CompileInlOwnerContext> pipeline;

        public CompileInlOwnerCommand(
            AsyncPackage package,
            OleMenuCommandService commandService,
            OutputPaneLogger logger)
        {
            this.package = package ?? throw new ArgumentNullException(nameof(package));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));

            pipeline = new PipelineRunner<CompileInlOwnerContext>(
                "CompileInlOwner",
                new IPipelineStep<CompileInlOwnerContext>[]
                {
                    new ResolveTargetInlStep(),
                    new CollectIncludePathsStep(),
                    new EnumerateSourceFilesStep(),
                    new ExtractIncludesStep(),
                    new BuildIncludeGraphStep(),
                    new FindOwnerCandidatesStep(),
                    new SelectTargetCppsStep(),
                    new SaveModifiedDocumentsStep(),
                    new CompileCppsStep()
                },
                logger);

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
            command.Visible = true;
            command.Enabled = SourceFileClassifier.IsInlFile(activePath);
        }

        private void Execute(object sender, EventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            var dte = GetDte();
            if (dte == null)
            {
                return;
            }

            var context = new CompileInlOwnerContext(package, dte, logger);

            _ = package.JoinableTaskFactory.RunAsync(async () =>
            {
                await pipeline.RunAsync(context, package.DisposalToken);
            });
        }

        private DTE2 GetDte()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return Package.GetGlobalService(typeof(DTE)) as DTE2;
        }

        private string GetActiveDocumentPath()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                return GetDte()?.ActiveDocument?.FullName;
            }
            catch
            {
                return null;
            }
        }
    }
}

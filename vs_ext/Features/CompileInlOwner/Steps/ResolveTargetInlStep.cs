using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using CompileExtension.Core.Pipeline;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 1: Resolves and validates the target .inl file from the active Visual Studio document.
    /// </summary>
    internal sealed class ResolveTargetInlStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "ResolveTargetInl";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            string activePath = null;
            try
            {
                activePath = context.Dte.ActiveDocument?.FullName;
            }
            catch
            {
                activePath = null;
            }

            if (!SourceFileClassifier.IsInlFile(activePath))
            {
                VsShellUtilities.ShowMessageBox(
                    context.Package,
                    "アクティブなドキュメントが .inl ファイルではありません。",
                    "CompileExtension - Compile .inl Owner",
                    OLEMSGICON.OLEMSGICON_INFO,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return PipelineOutcome.Stop;
            }

            context.TargetInlPath = Path.GetFullPath(activePath);
            context.Logger.Log($"Target .inl: {context.TargetInlPath}");
            return PipelineOutcome.Continue;
        }
    }
}

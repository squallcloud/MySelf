using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using CompileExtension.Core.Pipeline;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 7: Finalizes which .cpp file(s) to compile (warn on 0, auto-select on 1, prompt dialog on multiple).
    /// </summary>
    internal sealed class SelectTargetCppsStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "SelectTargetCpps";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var candidates = context.OwnerCandidates;
            if (candidates == null || candidates.Count == 0)
            {
                var fileName = Path.GetFileName(context.TargetInlPath);
                context.Logger.Log($"No .cpp file found including: {context.TargetInlPath}");
                VsShellUtilities.ShowMessageBox(
                    context.Package,
                    $"{fileName} を include している .cpp ファイルが見つかりませんでした。",
                    "CompileExtension - Compile .inl Owner",
                    OLEMSGICON.OLEMSGICON_WARNING,
                    OLEMSGBUTTON.OLEMSGBUTTON_OK,
                    OLEMSGDEFBUTTON.OLEMSGDEFBUTTON_FIRST);
                return PipelineOutcome.Stop;
            }

            if (candidates.Count == 1)
            {
                context.SelectedCppPaths = new[] { candidates[0].CppFilePath };
                return PipelineOutcome.Continue;
            }

            var dialog = new SelectCppDialog(context.TargetInlPath, candidates);
            var result = dialog.ShowModal();
            if (result != true || dialog.SelectedCppPaths.Count == 0)
            {
                context.Logger.Log("Compile .inl owner cancelled by user.");
                return PipelineOutcome.Stop;
            }

            context.SelectedCppPaths = dialog.SelectedCppPaths;
            return PipelineOutcome.Continue;
        }
    }
}

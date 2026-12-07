using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core.Pipeline;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 8: Saves modified documents before compilation so recent .inl/header edits are compiled.
    /// </summary>
    internal sealed class SaveModifiedDocumentsStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "SaveModifiedDocuments";

        public async Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            try
            {
                context.Dte.Documents.SaveAll();
            }
            catch (Exception ex)
            {
                context.Logger.Log($"SaveAll warning: {ex.Message}");
            }

            return PipelineOutcome.Continue;
        }
    }
}

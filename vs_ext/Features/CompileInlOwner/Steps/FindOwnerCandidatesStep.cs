using System.Threading;
using System.Threading.Tasks;
using CompileExtension.Core.Pipeline;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 6: Traverses the reverse include graph on a background thread to find and rank owner .cpp candidates.
    /// </summary>
    internal sealed class FindOwnerCandidatesStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "FindOwnerCandidates";

        public Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                context.OwnerCandidates = context.IncludeGraph.FindOwners(
                    context.TargetInlPath,
                    context.IncludeDirectories);
                return PipelineOutcome.Continue;
            }, cancellationToken);
        }
    }
}

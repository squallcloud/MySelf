using System.Threading;
using System.Threading.Tasks;
using CompileExtension.Core.Pipeline;
using CompileExtension.Features.CompileInlOwner.Analysis;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 5: Builds the normalized reverse include dependency graph on a background thread.
    /// </summary>
    internal sealed class BuildIncludeGraphStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "BuildIncludeGraph";

        public Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                context.IncludeGraph = IncludeGraph.Build(context.SourceFiles, context.ParsedIncludesByFile);
                return PipelineOutcome.Continue;
            }, cancellationToken);
        }
    }
}

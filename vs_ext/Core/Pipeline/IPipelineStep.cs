using System.Threading;
using System.Threading.Tasks;

namespace CompileExtension.Core.Pipeline
{
    /// <summary>
    /// Represents a single, focused step within a sequential execution pipeline.
    /// </summary>
    /// <typeparam name="TContext">Shared context passed across all steps.</typeparam>
    internal interface IPipelineStep<in TContext>
    {
        /// <summary>
        /// Human-readable step name used for logging and diagnostics.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Executes this step against the shared context.
        /// </summary>
        Task<PipelineOutcome> ExecuteAsync(TContext context, CancellationToken cancellationToken);
    }
}

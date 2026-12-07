using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.Shell;

namespace CompileExtension.Core.Pipeline
{
    /// <summary>
    /// Executes an ordered sequence of <see cref="IPipelineStep{TContext}"/> instances
    /// with unified logging, timing, cancellation, and early-stop handling.
    /// </summary>
    internal sealed class PipelineRunner<TContext>
    {
        private readonly string pipelineName;
        private readonly IReadOnlyList<IPipelineStep<TContext>> steps;
        private readonly OutputPaneLogger logger;

        public PipelineRunner(
            string pipelineName,
            IReadOnlyList<IPipelineStep<TContext>> steps,
            OutputPaneLogger logger)
        {
            this.pipelineName = pipelineName ?? throw new ArgumentNullException(nameof(pipelineName));
            this.steps = steps ?? throw new ArgumentNullException(nameof(steps));
            this.logger = logger;
        }

        public async Task<PipelineOutcome> RunAsync(TContext context, CancellationToken cancellationToken)
        {
            var totalWatch = Stopwatch.StartNew();

            for (var i = 0; i < steps.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var step = steps[i];
                var stepWatch = Stopwatch.StartNew();
                var outcome = await step.ExecuteAsync(context, cancellationToken);
                stepWatch.Stop();

                await LogStepAsync(i + 1, steps.Count, step.Name, outcome, stepWatch.ElapsedMilliseconds, cancellationToken);

                if (outcome != PipelineOutcome.Continue)
                {
                    totalWatch.Stop();
                    await LogSummaryAsync(outcome, totalWatch.ElapsedMilliseconds, cancellationToken);
                    return outcome;
                }
            }

            totalWatch.Stop();
            await LogSummaryAsync(PipelineOutcome.Continue, totalWatch.ElapsedMilliseconds, cancellationToken);
            return PipelineOutcome.Continue;
        }

        private async Task LogStepAsync(
            int index,
            int total,
            string stepName,
            PipelineOutcome outcome,
            long elapsedMs,
            CancellationToken cancellationToken)
        {
            if (logger == null)
            {
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            logger.Log($"[{pipelineName}] Step {index}/{total} {stepName}: {outcome} ({elapsedMs} ms)");
        }

        private async Task LogSummaryAsync(
            PipelineOutcome finalOutcome,
            long totalElapsedMs,
            CancellationToken cancellationToken)
        {
            if (logger == null)
            {
                return;
            }

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            logger.Log($"[{pipelineName}] Finished with {finalOutcome} ({totalElapsedMs} ms)");
        }
    }
}

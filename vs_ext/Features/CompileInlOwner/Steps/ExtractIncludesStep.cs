using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CompileExtension.Core.Pipeline;
using CompileExtension.Features.CompileInlOwner.Analysis;

namespace CompileExtension.Features.CompileInlOwner.Steps
{
    /// <summary>
    /// Step 4: Parses each enumerated source file on a background thread to extract #include directives.
    /// </summary>
    internal sealed class ExtractIncludesStep : IPipelineStep<CompileInlOwnerContext>
    {
        public string Name => "ExtractIncludes";

        public Task<PipelineOutcome> ExecuteAsync(CompileInlOwnerContext context, CancellationToken cancellationToken)
        {
            return Task.Run(() =>
            {
                var parsed = new Dictionary<string, IReadOnlyList<string>>(
                    context.SourceFiles.Count,
                    StringComparer.OrdinalIgnoreCase);

                foreach (var entry in context.SourceFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    parsed[entry.FilePath] = IncludeParser.ReadIncludesSafe(entry.FilePath);
                }

                context.ParsedIncludesByFile = parsed;
                return PipelineOutcome.Continue;
            }, cancellationToken);
        }
    }
}

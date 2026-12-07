namespace CompileExtension.Core.Pipeline
{
    /// <summary>
    /// Controls pipeline execution flow after a step finishes.
    /// </summary>
    public enum PipelineOutcome
    {
        /// <summary>
        /// Proceed to the next step in the pipeline.
        /// </summary>
        Continue,

        /// <summary>
        /// Stop the pipeline gracefully (e.g., no candidates found or user cancelled).
        /// </summary>
        Stop,

        /// <summary>
        /// Stop the pipeline due to an error condition.
        /// </summary>
        Failed
    }
}

using System.Threading;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CompileExtension.Core
{
    /// <summary>
    /// Contract implemented by each feature bundled in the CompileExtension extension.
    /// </summary>
    internal interface IFeatureModule
    {
        /// <summary>
        /// Human-readable feature name for diagnostics and logging.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Initializes commands, services, or listeners for this feature on the UI thread.
        /// </summary>
        Task InitializeAsync(
            AsyncPackage package,
            OleMenuCommandService commandService,
            OutputPaneLogger logger,
            CancellationToken cancellationToken);
    }
}

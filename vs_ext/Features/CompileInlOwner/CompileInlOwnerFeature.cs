using System.Threading;
using Microsoft.VisualStudio.Shell;
using CompileExtension.Core;
using Task = System.Threading.Tasks.Task;

namespace CompileExtension.Features.CompileInlOwner
{
    /// <summary>
    /// Feature module for finding and compiling .cpp files that include an active .inl file.
    /// </summary>
    internal sealed class CompileInlOwnerFeature : IFeatureModule
    {
        public string Name => "CompileInlOwner";

        private CompileInlOwnerCommand command;

        public async Task InitializeAsync(
            AsyncPackage package,
            OleMenuCommandService commandService,
            OutputPaneLogger logger,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);
            command = new CompileInlOwnerCommand(package, commandService, logger);
        }
    }
}

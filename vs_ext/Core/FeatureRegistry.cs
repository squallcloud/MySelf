using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace CompileExtension.Core
{
    /// <summary>
    /// Registers and initializes all feature modules bundled in CompileExtension.
    /// </summary>
    internal sealed class FeatureRegistry
    {
        private readonly List<IFeatureModule> modules = new List<IFeatureModule>();

        public FeatureRegistry Register(IFeatureModule module)
        {
            if (module == null)
            {
                throw new ArgumentNullException(nameof(module));
            }

            modules.Add(module);
            return this;
        }

        public async Task InitializeAllAsync(
            AsyncPackage package,
            OleMenuCommandService commandService,
            OutputPaneLogger logger,
            CancellationToken cancellationToken)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            foreach (var module in modules)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await module.InitializeAsync(package, commandService, logger, cancellationToken);
                logger.Log($"Initialized feature: {module.Name}");
            }
        }
    }
}

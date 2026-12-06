using System;
using System.ComponentModel.Design;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using CompileExtension.Core;
using CompileExtension.Features.CompileInlOwner;
using Task = System.Threading.Tasks.Task;

namespace CompileExtension
{
    /// <summary>
    /// Main AsyncPackage hosting all CompileExtension build and compilation feature modules.
    /// </summary>
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [Guid(PackageIds.PackageGuidString)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideAutoLoad(UIContextGuids80.SolutionExists, PackageAutoLoadFlags.BackgroundLoad)]
    [ProvideAutoLoad(UIContextGuids80.NoSolution, PackageAutoLoadFlags.BackgroundLoad)]
    public sealed class CompileExtensionPackage : AsyncPackage
    {
        private FeatureRegistry featureRegistry;
        private OutputPaneLogger logger;

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            var commandService = await GetServiceAsync(typeof(IMenuCommandService)) as OleMenuCommandService;
            if (commandService == null)
            {
                return;
            }

            logger = new OutputPaneLogger(this);
            featureRegistry = new FeatureRegistry()
                .Register(new CompileInlOwnerFeature());

            await featureRegistry.InitializeAllAsync(this, commandService, logger, cancellationToken);
        }
    }
}

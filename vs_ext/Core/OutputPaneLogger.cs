using System;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace CompileExtension.Core
{
    /// <summary>
    /// Writes extension diagnostics and status messages to a dedicated Visual Studio Output pane.
    /// </summary>
    internal sealed class OutputPaneLogger
    {
        private const string PaneTitle = "CompileExtension";
        private readonly IServiceProvider serviceProvider;
        private IVsOutputWindowPane pane;
        private IVsOutputWindowPane buildPane;

        public OutputPaneLogger(IServiceProvider serviceProvider)
        {
            this.serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public void Log(string message)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            EnsurePane();
            pane?.OutputStringThreadSafe($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        }

        public void LogToBuildPane(string message)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            EnsureBuildPane();
            buildPane?.OutputStringThreadSafe($"{message}{Environment.NewLine}");
        }

        public void Activate()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            EnsurePane();
            pane?.Activate();
        }

        private void EnsurePane()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (pane != null)
            {
                return;
            }

            var outputWindow = serviceProvider.GetService(typeof(SVsOutputWindow)) as IVsOutputWindow;
            if (outputWindow == null)
            {
                return;
            }

            var paneGuid = PackageIds.OutputPaneGuid;
            outputWindow.GetPane(ref paneGuid, out pane);
            if (pane == null)
            {
                outputWindow.CreatePane(ref paneGuid, PaneTitle, fInitVisible: 1, fClearWithSolution: 1);
                outputWindow.GetPane(ref paneGuid, out pane);
            }
        }

        private void EnsureBuildPane()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (buildPane != null)
            {
                return;
            }

            var outputWindow = serviceProvider.GetService(typeof(SVsOutputWindow)) as IVsOutputWindow;
            if (outputWindow == null)
            {
                return;
            }

            var buildPaneGuid = VSConstants.GUID_BuildOutputWindowPane;
            outputWindow.GetPane(ref buildPaneGuid, out buildPane);
            if (buildPane == null)
            {
                outputWindow.CreatePane(ref buildPaneGuid, "Build", fInitVisible: 1, fClearWithSolution: 1);
                outputWindow.GetPane(ref buildPaneGuid, out buildPane);
            }
        }
    }
}

using System;

namespace CompileExtension
{
    /// <summary>
    /// Package, command set, menu, group, and command IDs shared with CompileExtensionPackage.vsct.
    /// </summary>
    internal static class PackageIds
    {
        public const string PackageGuidString = "ebdb6e35-6ec2-46ce-89e4-65a156d197d1";
        public const string CommandSetGuidString = "bbc05fea-f0a8-4659-a0a0-ae05ea4e5868";
        public const string OutputPaneGuidString = "e52c2a0e-d050-493f-8321-ba182b13c00c";

        public static readonly Guid CommandSet = new Guid(CommandSetGuidString);
        public static readonly Guid OutputPaneGuid = new Guid(OutputPaneGuidString);

        // Groups & Menus
        public const int BuildMenuGroup = 0x1010;
        public const int ToolsMenuGroup = 0x1020;
        public const int ToolsSubMenu = 0x1021;
        public const int ToolsSubMenuGroup = 0x1022;
        public const int CodeWindowContextGroup = 0x1030;

        // Feature Command IDs (reserve ranges per feature for future expansion)
        // 0x0100 - 0x01FF : CompileInlOwner
        public const int CompileInlOwnerCommandId = 0x0100;
    }
}

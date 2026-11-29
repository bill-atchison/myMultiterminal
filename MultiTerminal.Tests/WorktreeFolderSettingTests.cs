using System;
using System.IO;
using MultiTerminal.Services;
using Xunit;

namespace MultiTerminal.Tests
{
    /// <summary>
    /// The WorktreeFolder setting (task 08a01845): .claude\worktrees unless DotWorktrees is stored, and
    /// surviving a restart. Not covered: the Settings dialog checkbox.
    /// </summary>
    public sealed class WorktreeFolderSettingTests : IDisposable
    {
        private readonly string _dir;

        public WorktreeFolderSettingTests()
        {
            _dir = Path.Combine(Path.GetTempPath(), $"mt_wtfolder_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
            }
            catch
            {
                // A leaked temp folder is not worth failing a test run over.
            }
        }

        [Fact]
        public void An_unconfigured_install_keeps_claude_worktrees()
            => Assert.Equal(SettingsService.WorktreeFolderClaudeWorktrees, new SettingsService(_dir).GetWorktreeFolder());

        [Fact]
        public void DotWorktrees_survives_a_restart_and_switching_back_does_too()
        {
            new SettingsService(_dir).SetWorktreeFolder(SettingsService.WorktreeFolderDotWorktrees);
            Assert.Equal(SettingsService.WorktreeFolderDotWorktrees, new SettingsService(_dir).GetWorktreeFolder());

            new SettingsService(_dir).SetWorktreeFolder(SettingsService.WorktreeFolderClaudeWorktrees);
            Assert.Equal(SettingsService.WorktreeFolderClaudeWorktrees, new SettingsService(_dir).GetWorktreeFolder());
        }

        [Theory]
        [InlineData("garbage")]
        [InlineData(@"..\elsewhere")]
        [InlineData(null)]
        public void Anything_but_DotWorktrees_stores_claude_worktrees(string value)
        {
            new SettingsService(_dir).SetWorktreeFolder(value);
            Assert.Equal(SettingsService.WorktreeFolderClaudeWorktrees, new SettingsService(_dir).GetWorktreeFolder());
        }
    }
}

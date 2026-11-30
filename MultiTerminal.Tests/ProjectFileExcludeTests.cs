using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MultiTerminal.Services;
using Xunit;

namespace MultiTerminal.Tests
{
    /// <summary>
    /// Ticket 7ba66d37: an untracked .claude/project.json made a new project's checkout dirty, so the
    /// agent rules refused to move agents into their task worktree. These run real git on temp repos.
    /// </summary>
    public sealed class ProjectFileExcludeTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "mt-pjx-" + Guid.NewGuid().ToString("N")[..8]);

        public ProjectFileExcludeTests() => Directory.CreateDirectory(_root);

        [Fact]
        public async Task Untracked_project_file_is_excluded_and_status_is_clean()
        {
            InitRepo(_root);
            WriteProjectFile(_root);
            Assert.NotEqual("", Git(_root, "status", "--porcelain").Trim());

            await ProjectService.ExcludeUntrackedProjectFileAsync(_root);

            Assert.Equal("", Git(_root, "status", "--porcelain").Trim());
            Assert.Contains("/.claude/project.json", ExcludeLines(_root));
        }

        [Fact]
        public async Task Second_save_does_not_add_the_line_again()
        {
            InitRepo(_root);
            WriteProjectFile(_root);

            await ProjectService.ExcludeUntrackedProjectFileAsync(_root);
            await ProjectService.ExcludeUntrackedProjectFileAsync(_root);

            Assert.Single(ExcludeLines(_root), l => l == "/.claude/project.json");
        }

        [Fact]
        public async Task Committed_project_file_is_left_alone()
        {
            InitRepo(_root);
            WriteProjectFile(_root);
            Git(_root, "add", ".claude/project.json");
            Git(_root, "commit", "-m", "track project.json");
            var before = ExcludeLines(_root);

            await ProjectService.ExcludeUntrackedProjectFileAsync(_root);

            Assert.Equal(before, ExcludeLines(_root));
        }

        [Fact]
        public async Task Project_below_the_repo_root_gets_a_repo_relative_line()
        {
            InitRepo(_root);
            string sub = Path.Combine(_root, "apps", "web");
            Directory.CreateDirectory(sub);
            WriteProjectFile(sub);

            await ProjectService.ExcludeUntrackedProjectFileAsync(sub);

            Assert.Contains("/apps/web/.claude/project.json", ExcludeLines(_root));
            Assert.Equal("", Git(_root, "status", "--porcelain").Trim());
        }

        [Fact]
        public async Task Non_ascii_folder_is_excluded_once_across_saves()
        {
            // git prints this path C-quoted ("caf\303\251/..."); the pattern must not come from that text.
            InitRepo(_root);
            string sub = Path.Combine(_root, "café");
            Directory.CreateDirectory(sub);
            WriteProjectFile(sub);

            await ProjectService.ExcludeUntrackedProjectFileAsync(sub);
            await ProjectService.ExcludeUntrackedProjectFileAsync(sub);

            Assert.Equal("", Git(_root, "status", "--porcelain").Trim());
            Assert.Single(ExcludeLines(_root), l => l.EndsWith("/.claude/project.json", StringComparison.Ordinal));
        }

        [Fact]
        public async Task Bracketed_folder_hides_only_itself()
        {
            // Unescaped, /apps/[ab]/... would match apps/a and apps/b and miss apps/[ab].
            InitRepo(_root);
            string bracketed = Path.Combine(_root, "apps", "[ab]");
            string sibling = Path.Combine(_root, "apps", "a");
            Directory.CreateDirectory(bracketed);
            Directory.CreateDirectory(sibling);
            WriteProjectFile(bracketed);
            WriteProjectFile(sibling);

            await ProjectService.ExcludeUntrackedProjectFileAsync(bracketed);

            Assert.Equal("?? apps/a/.claude/project.json",
                Git(_root, "status", "--porcelain", "--untracked-files=all").Trim());
        }

        [Fact]
        public void Existing_line_is_not_appended_again()
        {
            string exclude = Path.Combine(_root, "info", "exclude");
            Directory.CreateDirectory(Path.GetDirectoryName(exclude));
            File.WriteAllText(exclude, "# comment\r\n/.worktrees/\r\n");

            GitInfoExclude.AppendLineIfMissing(exclude, "/.worktrees/");
            GitInfoExclude.AppendLineIfMissing(exclude, "/.claude/project.json");

            Assert.Equal(new[] { "# comment", "/.worktrees/", "/.claude/project.json" }, File.ReadAllLines(exclude));
        }

        [Fact]
        public async Task Folder_outside_git_is_a_no_op()
        {
            WriteProjectFile(_root);

            await ProjectService.ExcludeUntrackedProjectFileAsync(_root);

            Assert.False(Directory.Exists(Path.Combine(_root, ".git")));
        }

        private static void WriteProjectFile(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, ".claude"));
            File.WriteAllText(Path.Combine(dir, ".claude", "project.json"), "{}");
        }

        private static string[] ExcludeLines(string repo)
        {
            string path = Path.Combine(repo, ".git", "info", "exclude");
            return File.Exists(path) ? File.ReadAllLines(path).Select(l => l.Trim()).ToArray() : Array.Empty<string>();
        }

        private static void InitRepo(string dir)
        {
            Git(dir, "init", "-b", "master");
            Git(dir, "config", "user.email", "test@mt.local");
            Git(dir, "config", "user.name", "MT Test");
            Git(dir, "config", "commit.gpgsign", "false");
            File.WriteAllText(Path.Combine(dir, "README.md"), "seed");
            Git(dir, "add", "README.md");
            Git(dir, "commit", "-m", "initial commit");
        }

        private static string Git(string dir, params string[] args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                WorkingDirectory = dir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var proc = Process.Start(psi);
            string stdout = proc.StandardOutput.ReadToEnd();
            proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            Assert.True(proc.ExitCode == 0, $"git {string.Join(' ', args)} failed (exit {proc.ExitCode}) in {dir}");
            return stdout;
        }

        public void Dispose()
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

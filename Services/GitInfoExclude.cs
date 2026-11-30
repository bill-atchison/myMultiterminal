using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace MultiTerminal.Services
{
    /// <summary>
    /// The one writer for a repo's <c>info/exclude</c>, shared by WorktreeManager (<c>/.worktrees/</c>)
    /// and ProjectService (<c>.claude/project.json</c>, ticket 7ba66d37): both take <see cref="Lock"/>,
    /// so their read-then-append on the same file cannot interleave.
    /// </summary>
    internal static class GitInfoExclude
    {
        public static readonly SemaphoreSlim Lock = new SemaphoreSlim(1, 1);

        /// <summary>
        /// Appends <paramref name="line"/> unless the file already holds it. Caller holds <see cref="Lock"/>.
        /// Throws, writing nothing, for a path that is not <c>...\info\exclude</c> or whose <c>info</c> folder or
        /// <c>exclude</c> file is a symlink or junction (ticket 1c8c12da), so a crafted git dir cannot point the
        /// append at another file. A link above <c>info</c> is not checked: git has validated that folder as a
        /// git dir. ponytail: a deliberately linked info/exclude (dotfile setups) is refused too; that repo's
        /// project.json then stays untracked, logged only. Surface it like WorktreeManager if that ever bites.
        /// </summary>
        public static void AppendLineIfMissing(string excludePath, string line)
        {
            string dir = Path.GetDirectoryName(excludePath);
            if (!string.Equals(Path.GetFileName(excludePath), "exclude", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Path.GetFileName(dir), "info", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"not an info/exclude path: {excludePath}");
            if (IsLink(dir) || IsLink(excludePath))
                throw new InvalidOperationException($"info/exclude is reached through a link: {excludePath}");

            // CA3003: callers pass git's own answer for the repo's admin dir, not user input.
#pragma warning disable CA3003
            Directory.CreateDirectory(dir);
            string existing = File.Exists(excludePath) ? File.ReadAllText(excludePath) : "";
            if (existing.Split('\n').Any(l => l.TrimEnd('\r') == line)) return;
            string prefix = existing.Length > 0 && !existing.EndsWith('\n') ? Environment.NewLine : "";
            File.AppendAllText(excludePath, prefix + line + Environment.NewLine);
#pragma warning restore CA3003
        }

        private static bool IsLink(string path)
            => (File.Exists(path) || Directory.Exists(path))
               && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

        /// <summary>
        /// An anchored pattern matching exactly <paramref name="repoRelativePath"/> ('/' separated): git
        /// pattern characters are backslash-escaped, so a folder named <c>app[1]</c> matches only itself.
        /// </summary>
        public static string LiteralPattern(string repoRelativePath)
        {
            var sb = new StringBuilder("/");
            foreach (char c in repoRelativePath)
            {
                if (c is '\\' or '*' or '?' or '[' or ']') sb.Append('\\');
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}

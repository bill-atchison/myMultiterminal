using System.Text;

namespace MultiTerminal.Services
{
    /// <summary>
    /// The main window's title text (task 7b88db3e). The Mac's screenpipe records Windows window
    /// titles from the VM, so naming the focused pane's project and ticket here makes that work
    /// searchable. Pure.
    /// </summary>
    public static class MainWindowTitle
    {
        /// <summary>Longest task title shown before it is cut with an ellipsis.</summary>
        public const int MaxTaskTitleLength = 60;

        /// <summary>
        /// <c>MultiTerminal — {project} · {pane}: {task} (REST API :{port})</c> while a named pane is
        /// focused, leaving out any part that is missing; <paramref name="idleTitle"/> otherwise.
        /// </summary>
        public static string Format(string idleTitle, int? port, string project, string paneName, string taskTitle)
        {
            string pane = Clean(paneName);
            if (pane.Length == 0) return idleTitle ?? "MultiTerminal";

            var sb = new StringBuilder("MultiTerminal — ");
            string proj = Clean(project);
            if (proj.Length > 0) sb.Append(proj).Append(" · ");
            sb.Append(pane);

            string task = Trim(Clean(taskTitle));
            if (task.Length > 0) sb.Append(": ").Append(task);

            if (port.HasValue) sb.Append(" (REST API :").Append(port.Value).Append(')');
            return sb.ToString();
        }

        // Titles and names are typed by agents and users: no newlines or other control characters in a caption.
        private static string Clean(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
                sb.Append(char.IsControl(c) ? ' ' : c);
            return sb.ToString().Trim();
        }

        private static string Trim(string s)
        {
            if (s.Length <= MaxTaskTitleLength) return s;
            int cut = MaxTaskTitleLength - 1;
            if (char.IsHighSurrogate(s[cut - 1])) cut--; // never split a surrogate pair
            return s.Substring(0, cut).TrimEnd() + "…";
        }
    }
}

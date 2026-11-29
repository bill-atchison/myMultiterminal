using MultiTerminal.Services;
using Xunit;

namespace MultiTerminal.Tests
{
    /// <summary>
    /// Task 7b88db3e: the main window title names the focused pane's project and ticket so screenpipe
    /// can search it. The focus wiring in MainForm runs live only.
    /// </summary>
    public class MainWindowTitleTests
    {
        private const string Idle = "MultiTerminal - REST API: Running on port 5050";

        [Fact]
        public void A_focused_pane_shows_project_pane_task_and_port()
        {
            Assert.Equal("MultiTerminal — myMultiterminal · Bob: Fix the title (REST API :5050)",
                MainWindowTitle.Format(Idle, 5050, "myMultiterminal", "Bob", "Fix the title"));
        }

        [Fact]
        public void No_focused_pane_keeps_the_idle_title()
        {
            Assert.Equal(Idle, MainWindowTitle.Format(Idle, 5050, "myMultiterminal", null, "Fix the title"));
            Assert.Equal(Idle, MainWindowTitle.Format(Idle, 5050, null, "   ", null));
        }

        [Fact]
        public void Missing_parts_are_left_out()
        {
            Assert.Equal("MultiTerminal — Bob (REST API :5050)", MainWindowTitle.Format(Idle, 5050, null, "Bob", ""));
            Assert.Equal("MultiTerminal — proj · Bob", MainWindowTitle.Format("v1", null, "proj", "Bob", null));
        }

        [Fact]
        public void A_long_task_title_is_cut_with_an_ellipsis()
        {
            string title = MainWindowTitle.Format(Idle, 5050, "p", "Bob", new string('x', 100));
            string task = title.Substring("MultiTerminal — p · Bob: ".Length, MainWindowTitle.MaxTaskTitleLength);
            Assert.EndsWith("…", task);
            Assert.EndsWith("… (REST API :5050)", title);
        }

        [Fact]
        public void Control_characters_become_spaces()
        {
            Assert.Equal("MultiTerminal — a b · Bob: t  x", MainWindowTitle.Format(Idle, null, "a\nb", "Bob", "t\r\nx"));
        }
    }
}

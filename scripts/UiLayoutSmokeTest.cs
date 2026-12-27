using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// A disconnected, native WinForms smoke test. It never connects to CRM.
internal static class UiLayoutSmokeTest
{
    private static int count;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 2) return 2;
        string host = args[1];
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string path = Path.Combine(host, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Type type = Assembly.LoadFrom(args[0]).GetType("BulkViewColumnEditor.EditorControl", true);
            Exercise(type, new Size(1600, 1500), 9f, false, false);
            Exercise(type, new Size(1200, 580), 9f, true, false);
            Exercise(type, new Size(640, 420), 9f, true, true);
            Exercise(type, new Size(1200, 600), 13.5f, true, true);
            Console.WriteLine(count + " UI layout checks passed.");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void Exercise(Type type, Size size, float fontSize, bool scrollY, bool scrollX)
    {
        using (var window = new Form { ClientSize = size, Font = new Font("Segoe UI", fontSize),
            ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) })
        using (var editor = (Control)Activator.CreateInstance(type))
        {
            editor.Font = window.Font;
            editor.Dock = DockStyle.Fill;
            window.Controls.Add(editor);
            window.Show();
            window.ClientSize = size;
            Application.DoEvents();
            var viewport = (Panel)Find(editor, "EditorViewport");
            var page = Find(editor, "EditorPage");
            var detail = (TabControl)Find(editor, "ResultDetails");
            var status = Find(editor, "EditorStatus");
            string description = size.Width + "x" + size.Height + " at " + fontSize + "pt";
            Console.WriteLine(description + ": viewport=" + viewport.ClientSize + ", content=" + page.Size + ", scroll=" + viewport.VerticalScroll.Visible + "/" + viewport.HorizontalScroll.Visible);
            Check(viewport.VerticalScroll.Visible == scrollY, description + " vertical scrollbar");
            Check(viewport.HorizontalScroll.Visible == scrollX, description + " horizontal scrollbar");
            Check(Find(editor, "ViewList").Height >= 65 && Find(editor, "ResultList").Height >= 65,
                description + " view and result grids retain height");
            foreach (DataGridView grid in Descendants(detail.TabPages[0]).OfType<DataGridView>())
                Check(grid.Height >= 90 && grid.Width > 170, description + " comparison grid retains usable size");
            var tabs = Descendants(editor).OfType<TabControl>().First(t => t.TabPages[0].Text == "Column template");
            foreach (Button button in Descendants(tabs.TabPages[0]).OfType<Button>())
            {
                Rectangle inside = tabs.TabPages[0].RectangleToClient(button.RectangleToScreen(button.ClientRectangle));
                Check(tabs.TabPages[0].ClientRectangle.Contains(inside) && button.Width >= button.GetPreferredSize(Size.Empty).Width,
                    description + " template button accessible: " + button.Text);
            }
            viewport.AutoScrollPosition = new Point(0, page.Height);
            Application.DoEvents();
            Rectangle visible = viewport.RectangleToClient(status.RectangleToScreen(status.ClientRectangle));
            Check(visible.Top >= 0 && visible.Bottom <= viewport.ClientRectangle.Bottom, description + " scroll reaches bottom status");
            if (scrollX)
            {
                viewport.AutoScrollPosition = new Point(page.Width, 0);
                Application.DoEvents();
                Rectangle pageBounds = viewport.RectangleToClient(page.RectangleToScreen(page.ClientRectangle));
                Check(pageBounds.Right <= viewport.ClientRectangle.Right, description + " scroll reaches right edge");
            }
            tabs.SelectedIndex = 1;
            Application.DoEvents();
            tabs.SelectedIndex = 0;
            Application.DoEvents();
            Check(detail.Height >= 150, description + " comparison survives tab switching");
            // Resize the same editor, not merely opening separate forms at different sizes.
            window.ClientSize = new Size(760, 450);
            Application.DoEvents();
            Check(viewport.VerticalScroll.Visible && viewport.HorizontalScroll.Visible, description + " can shrink after opening");
            window.ClientSize = size;
            Application.DoEvents();
            Check(viewport.VerticalScroll.Visible == scrollY && viewport.HorizontalScroll.Visible == scrollX,
                description + " recalculates scrollbars after growing");
            window.Close();
        }
    }

    private static System.Collections.Generic.IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }
    private static Control Find(Control root, string name) { return Descendants(root).First(c => c.Name == name); }
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + description);
        count++;
        Console.WriteLine("PASS: " + description);
    }
}

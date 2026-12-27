using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace BulkViewColumnEditor
{
    internal sealed class TemplateItem
    {
        public FieldChoice Field { get; set; }
        public int Width { get; set; }
    }

    internal sealed class TemplateModeChoice
    {
        public TemplateMode Value { get; set; }
        public string Label { get; set; }
        public override string ToString() => Label;
    }

    // Ordered selection UI. Editing the template never writes anything to CRM.
    internal sealed class TemplateControl : UserControl
    {
        private string entityName;
        private List<FieldChoice> fields = new List<FieldChoice>();
        private readonly ListBox available = new ListBox
        { Dock = DockStyle.Fill, SelectionMode = SelectionMode.MultiExtended, HorizontalScrollbar = true, IntegralHeight = false };
        private readonly TextBox filter = new TextBox { Width = 190 };
        private readonly ComboBox mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };
        private readonly CheckBox keepWidths = new CheckBox { Text = "Keep existing widths", Checked = true, AutoSize = true, Margin = new Padding(8, 7, 4, 0) };
        private readonly DataGridView selected = new DataGridView
        {
            Dock = DockStyle.Fill, RowHeadersVisible = false, AllowUserToAddRows = false,
            AllowUserToDeleteRows = false, AutoGenerateColumns = false, MultiSelect = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window
        };
        private readonly Button add = ButtonOf("Add selected  >");
        private readonly Button remove = ButtonOf("<  Remove selected");
        private readonly Button up = ButtonOf("Move up");
        private readonly Button down = ButtonOf("Move down");
        private readonly Button clear = ButtonOf("Clear template");
        private readonly Button paste = ButtonOf("Paste ordered list");
        private readonly Button save = ButtonOf("Save template");
        private readonly Button load = ButtonOf("Load template...");
        private readonly FlowLayoutPanel options = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        private readonly TableLayoutPanel commands = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 5, Margin = new Padding(3), Padding = new Padding(0) };
        private bool filling;
        public event EventHandler TemplateChanged;
        public TemplateMode Mode => ((TemplateModeChoice)mode.SelectedItem).Value;
        public bool KeepWidths => keepWidths.Checked;

        public TemplateControl()
        {
            Dock = DockStyle.Fill;
            mode.Items.AddRange(new object[]
            {
                new TemplateModeChoice { Value = TemplateMode.ReplaceExact, Label = "Replace exact layout" },
                new TemplateModeChoice { Value = TemplateMode.AppendMissing, Label = "Append missing columns" },
                new TemplateModeChoice { Value = TemplateMode.RemoveSelected, Label = "Remove selected columns" }
            });
            mode.SelectedIndex = 0;

            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(4) };
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(outer);
            options.Controls.AddRange(new Control[] { TextLabel("Mode"), mode, TextLabel("Search fields"), filter, keepWidths, paste, save, load });
            outer.Controls.Add(options, 0, 0);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.Controls.Add(TextLabel("Available fields (Ctrl / Shift for multiple)"), 0, 0);
            body.Controls.Add(TextLabel("Ordered template"), 2, 0);
            body.Controls.Add(available, 0, 1);
            // Size the command column to its labels, not an arbitrary width. The page
            // scrolls as a whole, so the five actions never need a tiny nested scrollbar.
            commands.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            int commandRow = 0;
            foreach (var button in new[] { add, remove, up, down, clear })
            {
                button.Dock = DockStyle.Fill;
                commands.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                commands.Controls.Add(button, 0, commandRow++);
            }
            body.Controls.Add(commands, 1, 1);

            selected.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = 36, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            selected.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Field", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable });
            selected.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Width (px)", Width = 84, SortMode = DataGridViewColumnSortMode.NotSortable });
            body.Controls.Add(selected, 2, 1);
            outer.Controls.Add(body, 0, 1);

            filter.TextChanged += (s, e) => RefreshAvailable();
            mode.SelectedIndexChanged += (s, e) => { keepWidths.Enabled = Mode != TemplateMode.RemoveSelected; Notify(); };
            keepWidths.CheckedChanged += (s, e) => Notify();
            add.Click += (s, e) => AddSelected();
            available.DoubleClick += (s, e) => AddSelected();
            remove.Click += (s, e) => RemoveSelected();
            up.Click += (s, e) => MoveRows(-1);
            down.Click += (s, e) => MoveRows(1);
            clear.Click += (s, e) => { selected.Rows.Clear(); RefreshAvailable(); Notify(); };
            paste.Click += (s, e) => PasteOrderedList();
            save.Click += (s, e) => SaveTemplate();
            load.Click += (s, e) => LoadTemplate();
            selected.CellValueChanged += (s, e) => { if (!filling) Notify(); };
            selected.CellValidating += (s, e) =>
            {
                if (filling || e.ColumnIndex != 2 || e.RowIndex < 0) return;
                var row = selected.Rows[e.RowIndex];
                var valid = int.TryParse(Convert.ToString(e.FormattedValue), out var value) && value >= 20 && value <= 1000;
                row.ErrorText = valid ? "" : "Width must be between 20 and 1000 pixels.";
                e.Cancel = !valid;
            };
        }

        internal int MinimumContentHeight(int availableWidth)
        {
            double scale = Math.Max(1.0, Math.Max(DeviceDpi / 96.0, Font.Height / 13.0));
            int Scaled(int pixels) => (int)Math.Ceiling(pixels * scale);
            int optionsHeight = options.GetPreferredSize(new Size(Math.Max(1, availableWidth - Scaled(20)), 0)).Height + options.Margin.Vertical;
            int commandHeight = commands.GetPreferredSize(Size.Empty).Height + commands.Margin.Vertical;
            return optionsHeight + Math.Max(Scaled(190), commandHeight) + Scaled(48);
        }

        public void SetFields(IEnumerable<FieldChoice> values, bool preserveTemplate, string logicalEntityName = null)
        {
            entityName = logicalEntityName;
            var previous = preserveTemplate ? ReadItems(false) : new List<TemplateItem>();
            fields = (values ?? Enumerable.Empty<FieldChoice>()).ToList();
            var normalized = new List<TemplateItem>();
            foreach (var item in previous)
            {
                var field = fields.FirstOrDefault(f => Same(f.LogicalName, item.Field.LogicalName));
                if (field != null) normalized.Add(new TemplateItem { Field = field, Width = item.Width });
            }
            SetItems(normalized);
            RefreshAvailable();
            Notify();
        }

        public List<TemplateColumn> Snapshot()
        {
            selected.EndEdit();
            return ReadItems(true).Select(i => new TemplateColumn { LogicalName = i.Field.LogicalName, Width = i.Width }).ToList();
        }

        private List<TemplateItem> ReadItems(bool strict)
        {
            var result = new List<TemplateItem>();
            foreach (DataGridViewRow row in selected.Rows)
            {
                var field = row.Tag as FieldChoice;
                if (field == null) continue;
                if (!int.TryParse(Convert.ToString(row.Cells[2].Value), out var width) || width < 20 || width > 1000)
                {
                    if (strict) throw new InvalidOperationException("Width for " + field.Label + " must be between 20 and 1000 pixels.");
                    width = 150;
                }
                result.Add(new TemplateItem { Field = field, Width = width });
            }
            return result;
        }

        private void SetItems(List<TemplateItem> items, IEnumerable<int> selection = null)
        {
            filling = true;
            selected.Rows.Clear();
            foreach (var item in items)
            {
                var index = selected.Rows.Add(selected.Rows.Count + 1, item.Field.ToString(), item.Width);
                selected.Rows[index].Tag = item.Field;
            }
            selected.ClearSelection();
            if (selection != null)
                foreach (var index in selection.Where(i => i >= 0 && i < selected.Rows.Count)) selected.Rows[index].Selected = true;
            filling = false;
        }

        private void RefreshAvailable()
        {
            var selectedNames = new HashSet<string>(ReadItems(false).Select(i => i.Field.LogicalName), StringComparer.OrdinalIgnoreCase);
            var term = filter.Text.Trim();
            available.BeginUpdate();
            available.Items.Clear();
            foreach (var field in fields.Where(f => !selectedNames.Contains(f.LogicalName) &&
                (term.Length == 0 || f.Label.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                 f.LogicalName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)))
                available.Items.Add(field);
            available.EndUpdate();
        }

        private void AddSelected()
        {
            selected.EndEdit();
            var items = ReadItems(false);
            var start = items.Count;
            foreach (FieldChoice f in available.SelectedItems)
                if (!items.Any(i => Same(i.Field.LogicalName, f.LogicalName))) items.Add(new TemplateItem { Field = f, Width = 150 });
            SetItems(items, Enumerable.Range(start, items.Count - start));
            RefreshAvailable();
            Notify();
        }

        private void RemoveSelected()
        {
            selected.EndEdit();
            var ids = new HashSet<int>(selected.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Index));
            var items = ReadItems(false).Where((item, index) => !ids.Contains(index)).ToList();
            SetItems(items);
            RefreshAvailable();
            Notify();
        }

        private void MoveRows(int direction)
        {
            selected.EndEdit();
            var items = ReadItems(false);
            var picked = items.Select((item, index) => selected.Rows[index].Selected).ToArray();
            if (direction < 0)
            {
                for (int i = 1; i < items.Count; i++)
                    if (picked[i] && !picked[i - 1]) Swap(items, picked, i, i - 1);
            }
            else
            {
                for (int i = items.Count - 2; i >= 0; i--)
                    if (picked[i] && !picked[i + 1]) Swap(items, picked, i, i + 1);
            }
            SetItems(items, Enumerable.Range(0, items.Count).Where(i => picked[i]).ToList());
            Notify();
        }

        private static void Swap(List<TemplateItem> items, bool[] selectedFlags, int left, int right)
        {
            var item = items[left]; items[left] = items[right]; items[right] = item;
            var flag = selectedFlags[left]; selectedFlags[left] = selectedFlags[right]; selectedFlags[right] = flag;
        }

        private void SaveTemplate()
        {
            if (string.IsNullOrEmpty(entityName)) return;
            try
            {
                var template = new TemplateFile { EntityName = entityName, Mode = Mode, KeepExistingWidths = KeepWidths, Columns = Snapshot() };
                template.Validate();
                using (var dialog = new SaveFileDialog
                {
                    Title = "Save portable column template", Filter = "Column template (*.xml)|*.xml",
                    DefaultExt = "xml", AddExtension = true, FileName = "ColumnTemplate_" + entityName + ".xml"
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    template.SaveNew(dialog.FileName);
                    MessageBox.Show(this, "Template saved. It contains field logical names and layout settings only.", "Template", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Save template", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        private void LoadTemplate()
        {
            if (string.IsNullOrEmpty(entityName)) return;
            using (var dialog = new OpenFileDialog { Title = "Load column template", Filter = "Column template (*.xml)|*.xml", CheckFileExists = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var template = TemplateFile.Load(dialog.FileName, entityName, fields.Select(f => f.LogicalName));
                    var items = template.Columns.Select(c => new TemplateItem
                    {
                        Field = fields.Single(f => Same(f.LogicalName, c.LogicalName)), Width = c.Width
                    }).ToList();
                    // Only replace the current template after all fields have been validated.
                    mode.SelectedItem = mode.Items.Cast<TemplateModeChoice>().Single(m => m.Value == template.Mode);
                    keepWidths.Checked = template.KeepExistingWidths;
                    SetItems(items);
                    RefreshAvailable();
                    Notify();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Load template", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private void PasteOrderedList()
        {
            if (fields.Count == 0) return;
            using (var dialog = new Form { Text = "Paste ordered field list", Width = 600, Height = 500,
                StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false })
            {
                var box = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };
                var description = new Label { Text = "One field display name or logical name per line, in the desired order.\r\nNumbered lines are accepted. Existing template is replaced only if all names match uniquely.",
                    Dock = DockStyle.Top, Height = 48, Padding = new Padding(6) };
                var ok = new Button { Text = "Match fields", DialogResult = DialogResult.OK, AutoSize = true };
                var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 38 };
                buttons.Controls.AddRange(new Control[] { cancel, ok });
                dialog.Controls.Add(box); dialog.Controls.Add(description); dialog.Controls.Add(buttons);
                dialog.AcceptButton = ok; dialog.CancelButton = cancel;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var names = box.Lines.Select(x => Regex.Replace(x.Trim(), @"^\d+\s*(?:[.)\-:]\s*|\s+)", "")).Where(x => x.Length > 0).ToList();
                    if (names.Count == 0) throw new InvalidOperationException("Enter at least one field.");
                    var matched = new List<TemplateItem>();
                    var errors = new List<string>();
                    foreach (var name in names)
                    {
                        var exact = fields.Where(f => Same(f.LogicalName, name)).ToList();
                        if (exact.Count == 0) exact = fields.Where(f => Same(f.Label, name)).ToList();
                        if (exact.Count != 1)
                        {
                            errors.Add(name + (exact.Count == 0 ? ": not found" : ": ambiguous (" + string.Join(", ", exact.Select(f => f.LogicalName)) + ")"));
                            continue;
                        }
                        if (matched.Any(x => Same(x.Field.LogicalName, exact[0].LogicalName))) { errors.Add(name + ": duplicate"); continue; }
                        var old = ReadItems(false).FirstOrDefault(i => Same(i.Field.LogicalName, exact[0].LogicalName));
                        matched.Add(new TemplateItem { Field = exact[0], Width = old?.Width ?? 150 });
                    }
                    if (errors.Count > 0) throw new InvalidOperationException("No changes to template. Resolve the following fields using their logical names:\r\n" + string.Join("\r\n", errors));
                    SetItems(matched);
                    RefreshAvailable();
                    Notify();
                }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Field matching", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        private void Notify() { if (!filling) TemplateChanged?.Invoke(this, EventArgs.Empty); }
        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        private static Button ButtonOf(string text) => new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(0, 27) };
        private static Label TextLabel(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(4, 6, 3, 3) };
    }
}

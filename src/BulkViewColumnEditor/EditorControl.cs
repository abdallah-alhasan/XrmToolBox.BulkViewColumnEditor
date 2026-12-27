using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using McTools.Xrm.Connection;
using Microsoft.Xrm.Sdk;
using Label = System.Windows.Forms.Label;
using XrmToolBox.Extensibility;

namespace BulkViewColumnEditor
{
    public sealed class EditorControl : PluginControlBase
    {
        private readonly ComboBox entities = DropDown();
        private readonly ComboBox attributes = DropDown();
        private readonly ComboBox operations = DropDown();
        private readonly NumericUpDown width = new NumericUpDown { Minimum = 20, Maximum = 1000, Value = 150, Width = 72 };
        private readonly NumericUpDown position = new NumericUpDown { Minimum = 0, Maximum = 500, Value = 0, Width = 72 };
        private readonly Button loadEntities = new Button { Text = "Load entities", AutoSize = true };
        private readonly Button loadViews = new Button { Text = "Load views", AutoSize = true };
        private readonly Button selectAll = new Button { Text = "Select all", AutoSize = true };
        private readonly Button clearSelection = new Button { Text = "Clear", AutoSize = true };
        private readonly Button preview = new Button { Text = "Preview changes", AutoSize = true };
        private readonly DataGridView views = Grid();
        private readonly DataGridView changes = Grid();
        private readonly TextBox xmlPreview = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9) };
        private readonly Label status = new Label { AutoSize = true, Text = "Connect to an environment and load entities.", Padding = new Padding(6) };
        private EntityViews current;
        private int connectionGeneration;
        private bool busy;

        public EditorControl()
        {
            Dock = DockStyle.Fill;
            var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(8) };
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(page);
            var headline = new Label { Text = "Bulk View Column Editor  •  Preview build", Font = new Font(Font.FontFamily, 13, FontStyle.Bold), AutoSize = true, Padding = new Padding(0, 4, 0, 8) };
            page.Controls.Add(headline, 0, 0);
            entities.Width = 290;
            attributes.Width = 250;
            operations.Width = 104;
            operations.DataSource = Enum.GetValues(typeof(EditOperation));
            page.Controls.Add(Bar(loadEntities, Caption("Entity"), entities, loadViews, selectAll, clearSelection), 0, 1);
            page.Controls.Add(Bar(Caption("Column"), attributes, Caption("Operation"), operations,
                Caption("Width (px)"), width, Caption("Position (0 = last)"), position, preview), 0, 2);
            views.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Use", HeaderText = "", Width = 35, ReadOnly = false });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "View name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", Width = 95, ReadOnly = true });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Editable", Width = 80, ReadOnly = true });
            views.CurrentCellDirtyStateChanged += (s, e) => { if (views.IsCurrentCellDirty) views.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            page.Controls.Add(views, 0, 3);
            changes.ReadOnly = true;
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "View", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Status", Width = 95 });
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Result", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
            split.Panel1.Controls.Add(changes);
            split.Panel2.Controls.Add(xmlPreview);
            page.Controls.Add(split, 0, 4);
            page.Controls.Add(status, 0, 5);
            changes.SelectionChanged += (s, e) => ShowXml();
            loadEntities.Click += (s, e) => ExecuteMethod(ReadEntities);
            loadViews.Click += (s, e) => ExecuteMethod(ReadViews);
            entities.SelectedIndexChanged += (s, e) => { ResetViews(); UpdateControls(); };
            selectAll.Click += (s, e) => SetSelection(true);
            clearSelection.Click += (s, e) => SetSelection(false);
            preview.Click += (s, e) => Preview();
            operations.SelectedIndexChanged += (s, e) => { ClearResults(); UpdateControls(); };
            attributes.SelectedIndexChanged += (s, e) => ClearResults();
            views.CellValueChanged += (s, e) => ClearResults();
            width.ValueChanged += (s, e) => ClearResults();
            position.ValueChanged += (s, e) => ClearResults();
            UpdateControls();
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            connectionGeneration++;
            entities.DataSource = null;
            ResetViews();
            status.Text = "Connection changed. Load entities.";
            UpdateControls();
        }

        private void ReadEntities()
        {
            if (busy || Service == null) return;
            ResetViews();
            var repository = new CrmViewRepository(Service);
            var generation = connectionGeneration;
            SetBusy(true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Loading entity metadata...",
                Work = (worker, e) => e.Result = repository.LoadEntities(),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (generation != connectionGeneration) return;
                    if (e.Error != null) { Error(e.Error); return; }
                    entities.DataSource = e.Result;
                    status.Text = "Choose an entity and load its views.";
                    UpdateControls();
                }
            });
        }

        private void ReadViews()
        {
            if (busy || Service == null || !(entities.SelectedItem is FieldChoice choice)) return;
            ResetViews();
            var repository = new CrmViewRepository(Service);
            var generation = connectionGeneration;
            SetBusy(true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Loading view definitions...",
                Work = (worker, e) => e.Result = repository.LoadViews(choice.LogicalName),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (generation != connectionGeneration) return;
                    if (e.Error != null) { Error(e.Error); return; }
                    current = (EntityViews)e.Result;
                    attributes.DataSource = current.Fields;
                    foreach (var view in current.Views)
                    {
                        var index = views.Rows.Add(false, view.Name, view.RecordType == "savedquery" ? "System" : "Personal", view.Customizable ? "Yes" : "No");
                        views.Rows[index].Tag = view;
                        views.Rows[index].Cells[0].ReadOnly = !view.Customizable;
                    }
                    status.Text = current.Views.Count + " views loaded. Select views and preview changes. " + current.PersonalViewWarning;
                    UpdateControls();
                }
            });
        }

        private void Preview()
        {
            if (current == null || !(attributes.SelectedItem is FieldChoice field)) return;
            views.EndEdit();
            ClearResults();
            var chosen = views.Rows.Cast<DataGridViewRow>()
                .Where(r => Equals(r.Cells[0].Value, true)).Select(r => (ViewDefinition)r.Tag).ToList();
            if (chosen.Count == 0) { status.Text = "Select at least one view."; return; }
            var operation = (EditOperation)operations.SelectedItem;
            var results = chosen.Select(v => ViewXmlEditor.Preview(v, field.LogicalName, operation,
                (int)width.Value, (int)position.Value, current.PrimaryId, current.PrimaryName)).ToList();
            foreach (var result in results)
            {
                int row = changes.Rows.Add(result.Original.Name, result.Status, result.Detail);
                changes.Rows[row].Tag = result;
            }
            status.Text = results.Count(r => r.Changed) + " ready, " +
                results.Count(r => r.Status == "Unchanged") + " unchanged, " +
                results.Count(r => r.Status == "Skipped") + " skipped. No CRM records modified.";
            if (changes.Rows.Count > 0) changes.CurrentCell = changes.Rows[0].Cells[0];
            ShowXml();
        }

        private void ShowXml()
        {
            var result = changes.CurrentRow?.Tag as EditResult;
            xmlPreview.Text = result == null ? "" :
                "ORIGINAL FETCHXML\r\n" + result.Original.FetchXml + "\r\n\r\nPROPOSED FETCHXML\r\n" + result.FetchXml +
                "\r\n\r\nORIGINAL LAYOUTXML\r\n" + result.Original.LayoutXml + "\r\n\r\nPROPOSED LAYOUTXML\r\n" + result.LayoutXml;
        }

        private void SetSelection(bool value)
        {
            foreach (DataGridViewRow row in views.Rows)
                if (!row.Cells[0].ReadOnly) row.Cells[0].Value = value;
            ClearResults();
        }

        private void SetBusy(bool value) { busy = value; UpdateControls(); }
        private void Error(Exception ex) { status.Text = "Error: " + ex.Message; }
        private void ResetViews() { current = null; views.Rows.Clear(); attributes.DataSource = null; ClearResults(); }
        private void ClearResults() { changes.Rows.Clear(); xmlPreview.Clear(); }
        private void UpdateControls()
        {
            loadEntities.Enabled = !busy;
            entities.Enabled = !busy;
            loadViews.Enabled = !busy && entities.SelectedItem is FieldChoice;
            attributes.Enabled = !busy && current != null;
            operations.Enabled = !busy && current != null;
            var op = operations.SelectedItem is EditOperation ? (EditOperation)operations.SelectedItem : EditOperation.Add;
            width.Enabled = !busy && current != null && (op == EditOperation.Add || op == EditOperation.Resize);
            position.Enabled = !busy && current != null && (op == EditOperation.Add || op == EditOperation.Move);
            preview.Enabled = !busy && current != null && attributes.SelectedItem is FieldChoice;
            selectAll.Enabled = clearSelection.Enabled = !busy && current != null;
            views.Enabled = !busy;
        }

        private static ComboBox DropDown() => new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private static Label Caption(string text) => new Label { Text = text, AutoSize = true, Margin = new Padding(8, 8, 3, 0) };
        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 6) };
            bar.Controls.AddRange(controls);
            return bar;
        }
        private static DataGridView Grid() => new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AutoGenerateColumns = false, RowHeadersVisible = false, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, BackgroundColor = SystemColors.Window
        };
    }
}

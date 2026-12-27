using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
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
        private readonly Button selectSystem = new Button { Text = "Select system views", AutoSize = true };
        private readonly Button clearSelection = new Button { Text = "Clear", AutoSize = true };
        private readonly Button preview = new Button { Text = "Preview changes", AutoSize = true };
        private readonly Button previewTemplate = new Button { Text = "Preview template", AutoSize = true };
        private readonly TemplateControl templateEditor = new TemplateControl();
        private readonly TabControl editorTabs = new TabControl { Dock = DockStyle.Fill };
        private readonly TabPage templateTab = new TabPage("Column template");
        private readonly TabPage singleTab = new TabPage("Single column");
        private readonly Button apply = new Button { Text = "Apply ready changes", AutoSize = true };
        private readonly Button restore = new Button { Text = "Restore backup", AutoSize = true };
        private readonly Button publish = new Button { Text = "Publish entity...", AutoSize = true };
        private readonly Button exportResults = new Button { Text = "Export results (CSV)", AutoSize = true, Enabled = false };
        private readonly ComparisonControl comparison = new ComparisonControl();
        private Dictionary<string, string> labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> pendingSystemPublish = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private List<EditResult> pending = new List<EditResult>();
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
            // Use a real scrolling viewport rather than docking the entire page into the
            // available area. A dock-filled table compresses its percentage rows to zero
            // when the host is short, hiding the comparison and status controls.
            var viewport = new Panel { Name = "EditorViewport", Dock = DockStyle.Fill, AutoScroll = true, TabStop = false };
            var page = new TableLayoutPanel { Name = "EditorPage", Anchor = AnchorStyles.Top | AnchorStyles.Left,
                ColumnCount = 1, RowCount = 8, Padding = new Padding(8) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, 320));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 28));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 26));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            viewport.Controls.Add(page);
            Controls.Add(viewport);
            var headline = new Label { Text = "Bulk View Column Editor  |  v" + typeof(EditorControl).Assembly.GetName().Version.ToString(3), Font = new Font(Font.FontFamily, 13, FontStyle.Bold), AutoSize = true, Padding = new Padding(0, 4, 0, 8) };
            page.Controls.Add(headline, 0, 0);
            entities.Width = 290;
            attributes.Width = 250;
            operations.Width = 104;
            operations.DataSource = Enum.GetValues(typeof(EditOperation));
            var entityBar = Bar(loadEntities, Caption("Entity"), entities, loadViews, selectAll, selectSystem, clearSelection);
            page.Controls.Add(entityBar, 0, 1);
            templateTab.Controls.Add(templateEditor);
            var singleBar = Bar(Caption("Column"), attributes, Caption("Operation"), operations,
                Caption("Width (px)"), width, Caption("Position (0 = last)"), position, preview);
            singleTab.Controls.Add(singleBar);
            editorTabs.TabPages.AddRange(new[] { templateTab, singleTab });
            editorTabs.SelectedTab = templateTab;
            page.Controls.Add(editorTabs, 0, 2);
            views.Name = "ViewList";
            views.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Use", HeaderText = "", Width = 35, ReadOnly = false });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "View name", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, ReadOnly = true });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Type", Width = 95, ReadOnly = true });
            views.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Editable", Width = 80, ReadOnly = true });
            views.CurrentCellDirtyStateChanged += (s, e) => { if (views.IsCurrentCellDirty) views.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            var actionBar = Bar(previewTemplate, apply, restore, publish, exportResults, Caption("System views are saved unpublished; personal views take effect immediately."));
            page.Controls.Add(actionBar, 0, 3);
            page.Controls.Add(views, 0, 4);
            changes.ReadOnly = true;
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "View", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Status", Width = 95 });
            changes.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Result", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });
            changes.Name = "ResultList";
            page.Controls.Add(changes, 0, 5);
            var detailTabs = new TabControl { Name = "ResultDetails", Dock = DockStyle.Fill };
            var layoutTab = new TabPage("Column comparison");
            var xmlTab = new TabPage("Raw XML");
            layoutTab.Controls.Add(comparison); xmlTab.Controls.Add(xmlPreview);
            detailTabs.TabPages.AddRange(new[] { layoutTab, xmlTab });
            page.Controls.Add(detailTabs, 0, 6);
            status.Name = "EditorStatus";
            page.Controls.Add(status, 0, 7);

            bool fitting = false;
            int ScalePixels(int pixels) => (int)Math.Ceiling(pixels * Math.Max(1.0, Math.Max(DeviceDpi / 96.0, Font.Height / 13.0)));
            int RowHeight(Control control, int innerWidth) => control.GetPreferredSize(new Size(Math.Max(1, innerWidth - control.Margin.Horizontal), 0)).Height + control.Margin.Vertical;
            int FitHeight(int contentWidth)
            {
                int innerWidth = Math.Max(1, contentWidth - page.Padding.Horizontal);
                status.MaximumSize = new Size(Math.Max(1, innerWidth - status.Margin.Horizontal), 0);
                int tabChrome = Math.Max(ScalePixels(34), editorTabs.ItemSize.Height + ScalePixels(12));
                int editorHeight = editorTabs.SelectedTab == templateTab
                    ? templateEditor.MinimumContentHeight(Math.Max(1, innerWidth - ScalePixels(20)))
                    : RowHeight(singleBar, innerWidth - ScalePixels(20));
                page.RowStyles[2].Height = editorHeight + tabChrome + editorTabs.Margin.Vertical;
                return page.Padding.Vertical + RowHeight(headline, innerWidth) + RowHeight(entityBar, innerWidth) +
                    (int)page.RowStyles[2].Height + RowHeight(actionBar, innerWidth) +
                    RowHeight(status, innerWidth) + ScalePixels(570);
            }
            void FitPage()
            {
                if (fitting || IsDisposed) return;
                fitting = true;
                try
                {
                    int availableWidth = Math.Max(1, viewport.Width);
                    int availableHeight = Math.Max(1, viewport.Height);
                    int minWidth = ScalePixels(900);
                    int contentWidth = Math.Max(minWidth, availableWidth);
                    int contentHeight = FitHeight(contentWidth);
                    // Reserve the scrollbar's width only if the page cannot fit vertically.
                    bool needsVerticalScroll = contentHeight > availableHeight ||
                        (contentWidth > availableWidth && contentHeight > availableHeight - SystemInformation.HorizontalScrollBarHeight);
                    if (needsVerticalScroll)
                    {
                        contentWidth = Math.Max(minWidth, availableWidth - SystemInformation.VerticalScrollBarWidth);
                        contentHeight = FitHeight(contentWidth);
                    }
                    int usableWidth = availableWidth - (needsVerticalScroll ? SystemInformation.VerticalScrollBarWidth : 0);
                    int usableHeight = availableHeight - (contentWidth > usableWidth ? SystemInformation.HorizontalScrollBarHeight : 0);
                    var desired = new Size(contentWidth, Math.Max(contentHeight, Math.Max(1, usableHeight)));
                    if (page.Size != desired) page.Size = desired;
                    if (viewport.AutoScrollMinSize != desired) viewport.AutoScrollMinSize = desired;
                }
                finally { fitting = false; }
            }
            viewport.Resize += (s, e) => FitPage();
            FontChanged += (s, e) => FitPage();
            DpiChangedAfterParent += (s, e) => FitPage();
            status.TextChanged += (s, e) => FitPage();
            editorTabs.SelectedIndexChanged += (s, e) => { ClearResults(); UpdateControls(); FitPage(); };
            changes.SelectionChanged += (s, e) => ShowXml();
            loadEntities.Click += (s, e) => ExecuteMethod(ReadEntities);
            loadViews.Click += (s, e) => ExecuteMethod(ReadViews);
            entities.SelectedIndexChanged += (s, e) => { ResetViews(); UpdateControls(); };
            selectAll.Click += (s, e) => SetSelection(true);
            selectSystem.Click += (s, e) => { foreach (DataGridViewRow row in views.Rows) if (!row.Cells[0].ReadOnly) row.Cells[0].Value = ((ViewDefinition)row.Tag).RecordType == "savedquery"; ClearResults(); };
            clearSelection.Click += (s, e) => SetSelection(false);
            preview.Click += (s, e) => Preview();
            previewTemplate.Click += (s, e) => PreviewOrderedTemplate();
            templateEditor.TemplateChanged += (s, e) => ClearResults();
            apply.Click += (s, e) => ExecuteMethod(ApplyPreview);
            restore.Click += (s, e) => ExecuteMethod(RestoreBackup);
            publish.Click += (s, e) => ExecuteMethod(PublishSelectedEntity);
            exportResults.Click += (s, e) => ExportResults();
            operations.SelectedIndexChanged += (s, e) => { ClearResults(); UpdateControls(); };
            attributes.SelectedIndexChanged += (s, e) => ClearResults();
            views.CellValueChanged += (s, e) => ClearResults();
            width.ValueChanged += (s, e) => ClearResults();
            position.ValueChanged += (s, e) => ClearResults();
            UpdateControls();
            FitPage();
        }

        public override void UpdateConnection(IOrganizationService newService, ConnectionDetail detail, string actionName, object parameter)
        {
            base.UpdateConnection(newService, detail, actionName, parameter);
            connectionGeneration++;
            pendingSystemPublish.Clear();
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
            ResetViews(false);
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
                    labels = current.Fields.GroupBy(x => x.LogicalName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.OrdinalIgnoreCase);
                    templateEditor.SetFields(current.Fields, true, current.EntityName);
                    foreach (var view in current.Views)
                    {
                        var index = views.Rows.Add(false, view.Name, view.RecordType == "savedquery" ? "System" : "Personal", view.Customizable ? "Yes" : "No");
                        views.Rows[index].Tag = view;
                        views.Rows[index].Cells[0].ReadOnly = !view.Customizable;
                    }
                    status.Text = current.Views.Count + " views loaded. Configure a template, select views, and preview. " + current.PersonalViewWarning;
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
            RenderPreview(results);
        }

        private void PreviewOrderedTemplate()
        {
            if (current == null || busy) return;
            views.EndEdit();
            ClearResults();
            var chosen = views.Rows.Cast<DataGridViewRow>()
                .Where(r => Equals(r.Cells[0].Value, true)).Select(r => (ViewDefinition)r.Tag).ToList();
            if (chosen.Count == 0) { status.Text = "Select at least one view."; return; }
            List<TemplateColumn> columns;
            try { columns = templateEditor.Snapshot(); }
            catch (Exception ex) { Error(ex); return; }
            if (columns.Count == 0) { status.Text = "Choose at least one template column; empty layouts are not allowed."; return; }
            var results = chosen.Select(v => ViewXmlEditor.PreviewTemplate(v, columns, templateEditor.Mode,
                templateEditor.KeepWidths, current.PrimaryId, current.PrimaryName)).ToList();
            RenderPreview(results);
        }

        private void RenderPreview(List<EditResult> results)
        {
            pending = results.Where(r => r.Changed).ToList();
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
            UpdateControls();
        }

        private void ShowXml()
        {
            var result = changes.CurrentRow?.Tag as EditResult;
            var written = changes.CurrentRow?.Tag as WriteResult;
            if (written != null)
            {
                var matchingLabels = entities.SelectedItem is FieldChoice selectedEntity &&
                    string.Equals(selectedEntity.LogicalName, written.Change.EntityName, StringComparison.OrdinalIgnoreCase) ? labels : null;
                comparison.ShowLayouts(written.IsRestore ? written.Change.ProposedLayout : written.Change.OriginalLayout,
                    written.IsRestore ? written.Change.OriginalLayout : written.Change.ProposedLayout, matchingLabels);
                xmlPreview.Text = written.Status + ": " + written.Detail + "\r\n\r\nORIGINAL FETCHXML\r\n" + written.Change.OriginalFetch +
                    "\r\n\r\nPROPOSED FETCHXML\r\n" + written.Change.ProposedFetch +
                    "\r\n\r\nORIGINAL LAYOUTXML\r\n" + written.Change.OriginalLayout +
                    "\r\n\r\nPROPOSED LAYOUTXML\r\n" + written.Change.ProposedLayout;
                return;
            }
            if (result == null) comparison.ResetComparison(); else comparison.ShowLayouts(result.Original.LayoutXml, result.LayoutXml, labels);
            xmlPreview.Text = result == null ? "" :
                "ORIGINAL FETCHXML\r\n" + result.Original.FetchXml + "\r\n\r\nPROPOSED FETCHXML\r\n" + result.FetchXml +
                "\r\n\r\nORIGINAL LAYOUTXML\r\n" + result.Original.LayoutXml + "\r\n\r\nPROPOSED LAYOUTXML\r\n" + result.LayoutXml;
        }

        private void ExportResults()
        {
            if (busy || changes.Rows.Count == 0) return;
            var rows = new List<ResultRow>();
            foreach (DataGridViewRow row in changes.Rows)
            {
                if (row.Tag is EditResult edit)
                    rows.Add(new ResultRow { ViewName = edit.Original.Name, ViewType = edit.Original.RecordType,
                        EntityName = edit.Original.EntityName, Status = edit.Status, Detail = edit.Detail });
                else if (row.Tag is WriteResult write)
                    rows.Add(new ResultRow { ViewName = write.Change.Name, ViewType = write.Change.Type,
                        EntityName = write.Change.EntityName, Status = write.Status, Detail = write.Detail });
            }
            if (rows.Count == 0) return;
            using (var dialog = new SaveFileDialog
            {
                Title = "Export current preview or operation results", Filter = "CSV file (*.csv)|*.csv",
                DefaultExt = "csv", AddExtension = true,
                FileName = "BulkViewResults_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ResultExport.SaveNew(dialog.FileName, rows); status.Text = "Exported " + rows.Count + " results to " + dialog.FileName; }
                catch (Exception ex) { Error(ex); }
            }
        }

        private void ApplyPreview()
        {
            if (busy || Service == null || current == null || pending.Count == 0) return;
            var ready = pending.ToList();
            var entity = current.EntityName;
            var systemCount = ready.Count(r => r.Original.RecordType == "savedquery");
            var personalCount = ready.Count - systemCount;
            string path;
            using (var dialog = new SaveFileDialog
            {
                Title = "Save the mandatory pre-change backup",
                Filter = "View backup (*.xml)|*.xml",
                DefaultExt = "xml", AddExtension = true, OverwritePrompt = true,
                FileName = "BulkViewBackup_" + entity + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".xml"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                path = dialog.FileName;
                // The runner creates a new file only; an existing backup is never overwritten.
                if (File.Exists(path)) { status.Text = "Choose a new backup filename. No changes made."; return; }
            }
            if (MessageBox.Show(this,
                "Apply " + ready.Count + " ready changes to " + entity + "?\r\n\r\n" +
                systemCount + " system views (unpublished), " + personalCount + " personal views (immediate).\r\n" +
                "The backup will be created before any updates:\r\n" + path +
                "\r\n\r\nViews changed since preview will be skipped. Individual updates may partially succeed.",
                "Confirm bulk update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var repository = new CrmViewRepository(Service);
            var generation = connectionGeneration;
            SetBusy(true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Backing up and updating selected views...",
                Work = (worker, e) =>
                {
                    var batch = ChangeBatch.FromPreview(repository.GetOrganizationId(), entity, ready);
                    e.Result = ChangeBatchRunner.Apply(repository, batch, path);
                },
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (generation != connectionGeneration) return;
                    if (e.Error != null) { ClearResults(); Error(e.Error); return; }
                    ShowWriteResults((List<WriteResult>)e.Result, "Backup: " + path);
                }
            });
        }

        private void RestoreBackup()
        {
            if (busy || Service == null) return;
            ChangeBatch batch;
            using (var dialog = new OpenFileDialog { Title = "Choose a Bulk View Column Editor backup", Filter = "View backup (*.xml)|*.xml", CheckFileExists = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { batch = ChangeBatch.Load(dialog.FileName); }
                catch (Exception ex) { Error(ex); return; }
            }
            if (MessageBox.Show(this,
                "Restore original definitions for " + batch.Changes.Count + " views of " + batch.EntityName +
                "?\r\n\r\nThe backup must match the connected organization. Only views that still match the proposed definition will be restored. " +
                "System views still require separate publication; personal views take effect immediately.",
                "Confirm rollback", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var repository = new CrmViewRepository(Service);
            var generation = connectionGeneration;
            SetBusy(true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Restoring original view definitions...",
                Work = (worker, e) => e.Result = ChangeBatchRunner.Restore(repository, batch),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (generation != connectionGeneration) return;
                    if (e.Error != null) { ClearResults(); Error(e.Error); return; }
                    ShowWriteResults((List<WriteResult>)e.Result, "Restore completed. Reload views before preparing further changes.");
                }
            });
        }

        private void ShowWriteResults(List<WriteResult> results, string note)
        {
            ResetViews(false);
            foreach (var result in results)
            {
                var row = changes.Rows.Add(result.Change.Name, result.Status, result.Detail);
                changes.Rows[row].Tag = result;
                if (result.Change.Type == "savedquery" && (result.Status == "Applied" || result.Status == "Restored" || result.Status == "Verify"))
                    pendingSystemPublish.Add(result.Change.EntityName);
            }
            status.Text = string.Join(", ", results.GroupBy(r => r.Status).Select(g => g.Count() + " " + g.Key)) + ". " + note;
            if (changes.Rows.Count > 0) changes.CurrentCell = changes.Rows[0].Cells[0];
            ShowXml();
            UpdateControls();
        }

        private void PublishSelectedEntity()
        {
            if (busy || Service == null || !(entities.SelectedItem is FieldChoice choice) ||
                !pendingSystemPublish.Contains(choice.LogicalName)) return;
            if (MessageBox.Show(this,
                "Publish customizations for " + choice.LogicalName +
                "?\r\n\r\nThis publishes ALL pending customizations for this entity, including unrelated changes made by other customizers. " +
                "Only proceed if you have reviewed and coordinated publishing.",
                "Confirm entity publication", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var repository = new CrmViewRepository(Service);
            var generation = connectionGeneration;
            SetBusy(true);
            WorkAsync(new WorkAsyncInfo
            {
                Message = "Publishing entity customizations...",
                Work = (worker, e) => repository.PublishEntity(choice.LogicalName),
                PostWorkCallBack = e =>
                {
                    SetBusy(false);
                    if (generation != connectionGeneration) return;
                    if (e.Error != null) { Error(e.Error); return; }
                    pendingSystemPublish.Remove(choice.LogicalName);
                    status.Text = "Entity customizations published. Reload views to verify.";
                    UpdateControls();
                }
            });
        }

        private void SetSelection(bool value)
        {
            foreach (DataGridViewRow row in views.Rows)
                if (!row.Cells[0].ReadOnly) row.Cells[0].Value = value;
            ClearResults();
        }

        private void SetBusy(bool value) { busy = value; UpdateControls(); }
        private void Error(Exception ex) { status.Text = "Error: " + ex.Message; }
        private void ResetViews(bool clearTemplate = true) { current = null; views.Rows.Clear(); attributes.DataSource = null; if (clearTemplate) { templateEditor.SetFields(new List<FieldChoice>(), false); labels.Clear(); } ClearResults(); }
        private void ClearResults() { pending.Clear(); changes.Rows.Clear(); xmlPreview.Clear(); comparison.ResetComparison(); apply.Enabled = false; exportResults.Enabled = false; }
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
            templateEditor.Enabled = !busy && current != null;
            editorTabs.Enabled = !busy;
            previewTemplate.Visible = editorTabs.SelectedTab == templateTab;
            previewTemplate.Enabled = !busy && current != null && editorTabs.SelectedTab == templateTab;
            selectAll.Enabled = selectSystem.Enabled = clearSelection.Enabled = !busy && current != null;
            views.Enabled = !busy;
            apply.Enabled = !busy && Service != null && current != null && pending.Count > 0;
            restore.Enabled = !busy && Service != null;
            publish.Enabled = !busy && Service != null && entities.SelectedItem is FieldChoice selected && pendingSystemPublish.Contains(selected.LogicalName);
            exportResults.Enabled = !busy && changes.Rows.Count > 0;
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

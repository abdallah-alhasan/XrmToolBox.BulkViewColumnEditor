using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BulkViewColumnEditor
{
    internal sealed class ComparisonControl : UserControl
    {
        private readonly DataGridView before = MakeGrid();
        private readonly DataGridView after = MakeGrid();
        private readonly Label message = new Label { AutoSize = true, Padding = new Padding(2), Text = "Select a preview or result row to compare layouts." };

        public ComparisonControl()
        {
            Dock = DockStyle.Fill;
            var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(4) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.Controls.Add(new Label { Text = "Expected before", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
            outer.Controls.Add(new Label { Text = "Target layout", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 1, 0);
            outer.Controls.Add(before, 0, 1); outer.Controls.Add(after, 1, 1);
            outer.Controls.Add(message, 0, 2); outer.SetColumnSpan(message, 2);
            Controls.Add(outer);
        }

        public void ResetComparison()
        {
            before.Rows.Clear(); after.Rows.Clear();
            message.Text = "Select a preview or result row to compare layouts.";
        }

        public void ShowLayouts(string original, string proposed, IDictionary<string, string> labels)
        {
            ResetComparison();
            try
            {
                var comparison = LayoutComparison.Create(original, proposed);
                Populate(before, comparison.Before, labels);
                Populate(after, comparison.After, labels);
                message.Text = comparison.Before.Count + " before columns, " + comparison.After.Count +
                    " target. Positions reflect the selected view's actual visible order.";
            }
            catch (Exception)
            {
                message.Text = "Layout comparison unavailable for this view. Inspect the Raw XML tab.";
            }
        }

        private static void Populate(DataGridView grid, IEnumerable<LayoutColumn> columns, IDictionary<string, string> labels)
        {
            foreach (var c in columns)
            {
                var name = labels != null && labels.TryGetValue(c.Name, out var label) ? label + " (" + c.Name + ")" : c.Name;
                var row = grid.Rows[grid.Rows.Add(c.Position, name, c.Width, c.Change)];
                if (c.Change == "Added") row.DefaultCellStyle.BackColor = Color.FromArgb(223, 244, 232);
                else if (c.Change == "Removed") row.DefaultCellStyle.BackColor = Color.FromArgb(252, 228, 228);
                else if (c.Change != "Unchanged") row.DefaultCellStyle.BackColor = Color.FromArgb(255, 243, 211);
                row.DefaultCellStyle.ForeColor = SystemColors.ControlText;
            }
            grid.ClearSelection();
        }

        private static DataGridView MakeGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, BackgroundColor = SystemColors.Window,
                AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "#", Width = 35, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Column", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Width", Width = 60, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Change", Width = 110, SortMode = DataGridViewColumnSortMode.NotSortable });
            return grid;
        }
    }
}

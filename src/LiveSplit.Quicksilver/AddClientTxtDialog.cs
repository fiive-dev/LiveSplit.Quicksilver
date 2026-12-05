using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveSplit.Quicksilver
{
    /// <summary>
    /// "Add a Client.txt": the files found on this PC (from other components' settings and the usual
    /// install folders), each with when the game last wrote to it, to tick; and Browse for any other.
    /// The newest one starts ticked. Built in code, no designer file.
    /// </summary>
    internal sealed class AddClientTxtDialog : Form
    {
        private readonly Func<string, FileCheck> check;
        private readonly Dictionary<string, FileCheck> checks = new Dictionary<string, FileCheck>(StringComparer.OrdinalIgnoreCase);
        private readonly Font bold;
        private readonly Func<DateTime> now;
        private readonly List<string> found;
        private readonly HashSet<string> ticked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly TableLayoutPanel rows = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = DockStyle.Top };
        private readonly Label hint = new Label { AutoSize = true, Dock = DockStyle.Top, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6) };
        private readonly Button add = new Button { Text = "Add", Width = 75, DialogResult = DialogResult.OK };
        private readonly Button browse = new Button { AutoSize = true };

        /// <summary>The ticked files, once the runner pressed Add.</summary>
        public List<string> Chosen => found.Where(p => ticked.Contains(p)).ToList();

        internal AddClientTxtDialog(IEnumerable<string> suggestions, Func<string, FileCheck> check, Func<DateTime> now = null)
        {
            this.check = check;
            this.now = now ?? (() => DateTime.Now);
            found = suggestions.ToList();
            bold = new Font(Font, FontStyle.Bold);

            Text = "Add a Client.txt";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(470, 300);
            Padding = new Padding(9);
            // A label docked in a plain panel doesn't wrap on its own: cap its width so it does.
            hint.MaximumSize = new Size(ClientSize.Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 6, 0);

            var newest = found
                .Select(p => (path: p, result: Checked(p)))
                .Where(x => x.result.Ok)
                .OrderByDescending(x => x.result.Written)
                .FirstOrDefault();
            if (newest.path != null) ticked.Add(newest.path);

            rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            browse.Click += Browse;
            var cancel = new Button { Text = "Cancel", Width = 75, DialogResult = DialogResult.Cancel };
            AcceptButton = add;
            CancelButton = cancel;

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Bottom, AutoSize = true };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(add);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var browseRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            browseRow.Controls.Add(browse);
            // Docked controls stack from the last added: add bottom-most first.
            scroll.Controls.Add(browseRow);
            scroll.Controls.Add(rows);
            scroll.Controls.Add(hint);
            scroll.Controls.Add(new Label { Text = "Found on this PC", AutoSize = true, Dock = DockStyle.Top, Font = bold, Margin = new Padding(3, 0, 3, 4) });

            Controls.Add(scroll);
            Controls.Add(buttons);
            Rebuild();
        }

        private void Rebuild()
        {
            rows.SuspendLayout();
            rows.Controls.Clear();
            rows.RowStyles.Clear();
            rows.RowCount = 0;
            int row = 0;
            foreach (var path in found)
            {
                var result = Checked(path);
                var box = new CheckBox { Checked = ticked.Contains(path), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) };
                var p = path;
                box.CheckedChanged += (s, e) =>
                {
                    if (box.Checked) ticked.Add(p);
                    else ticked.Remove(p);
                    add.Enabled = ticked.Count > 0;
                };
                rows.Controls.Add(box, 0, row);
                rows.SetRowSpan(box, 2);
                rows.Controls.Add(new Label { Text = ClientTxtFiles.Name(path), AutoSize = true, Font = bold, Margin = new Padding(3, 3, 3, 0) }, 1, row);
                rows.Controls.Add(new Label { Text = result.Text(now()), AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Right, Margin = new Padding(3, 3, 3, 0) }, 2, row);
                var pathLabel = new Label { Text = path, AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6) };
                rows.Controls.Add(pathLabel, 1, row + 1);
                rows.SetColumnSpan(pathLabel, 2);
                row += 2;
            }
            rows.RowCount = row;
            rows.ResumeLayout();

            hint.Text = found.Count > 0
                ? "We looked in your autosplitter's settings and the usual Steam and standalone folders, and found these. " +
                  "Nothing was read or sent. Tick the ones you play."
                : "We looked in your autosplitter's settings and the usual Steam and standalone folders, but didn't find a " +
                  "Client.txt. Nothing was read or sent. You'll find it in the logs folder inside your Path of Exile install.";
            browse.Text = found.Count > 0 ? "Browse for another..." : "Browse...";
            add.Enabled = ticked.Count > 0;
        }

        // Each file is opened once per window: a slow drive shouldn't make the window slower each rebuild.
        private FileCheck Checked(string path)
        {
            if (!checks.TryGetValue(path, out var result)) checks[path] = result = check(path);
            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) bold.Dispose();
            base.Dispose(disposing);
        }

        private void Browse(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog { Filter = "Client.txt|Client.txt|Text files|*.txt", FileName = "Client.txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                var path = dialog.FileName;
                if (!found.Contains(path, StringComparer.OrdinalIgnoreCase)) found.Add(path);
                ticked.Add(found.First(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
                Rebuild();
            }
        }
    }
}

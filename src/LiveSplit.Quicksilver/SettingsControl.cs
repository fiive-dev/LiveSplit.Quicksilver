using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using LiveSplit.Quicksilver.Sending;

namespace LiveSplit.Quicksilver
{
    /// <summary>What the settings tab reads and changes. Tests swap in fakes for the disk and the site.</summary>
    internal sealed class SettingsActions
    {
        public Func<List<string>> ReadPaths;
        public Action<List<string>> SavePaths;
        public Func<List<string>> Suggest = () => new List<string>();
        public Func<string, FileCheck> Check = ClientTxtFiles.Check;
        public Func<string> ReadStatus;
        public Func<string> LoadKey = KeyStore.Load;
        public Action<string> SaveKey;
        public Func<string, Answer> CheckKey = Sending.Site.CheckKey;
        public Func<DateTime> Now = () => DateTime.Now;
    }

    /// <summary>
    /// The Layout Settings tab: the LiveSplit key (checked with the site when the tab opens), the runner's
    /// Client.txt files (each checked when the tab opens), and what was sent last. Built in code, no designer file.
    /// </summary>
    public class SettingsControl : UserControl
    {
        private static readonly Color Good = Color.FromArgb(16, 124, 16);
        private static readonly Color Bad = Color.FromArgb(196, 43, 28);

        private readonly SettingsActions actions;
        private readonly TextBox key = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill };
        private readonly Label keyState = new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 6) };
        private readonly TableLayoutPanel files = new TableLayoutPanel { ColumnCount = 4, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
        private readonly Label status = new Label { AutoSize = true, Dock = DockStyle.Fill };
        private readonly System.Windows.Forms.Timer refresh = new System.Windows.Forms.Timer { Interval = 1000 };
        private readonly System.Windows.Forms.Timer keyPause = new System.Windows.Forms.Timer { Interval = 800 };
        private readonly Font bold;
        private int keyCheck;

        internal SettingsControl(SettingsActions actions)
        {
            this.actions = actions;
            bold = new Font(Font, FontStyle.Bold);

            // LiveSplit adds this control to its tab page as it is, without sizing it, so on its own it
            // would stay at the default 150 x 150 and squash everything. Filling the page fixes that.
            Dock = DockStyle.Fill;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(7) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            int row = 0;

            Span(layout, Linked(
                "quicksilver shows where you can improve your campaign time. At each split, reset and finish, this " +
                "uploads the latest part of your game's Client.txt log to quicksilver: the record of your run, like the " +
                "zones you entered, your levels and your deaths. Anything personal, like chat, whispers, other " +
                "players' names and file paths, is removed on this PC before anything is uploaded.",
                "quicksilver", "/"), ref row);

            Span(layout, Heading("LiveSplit key"), ref row);
            Span(layout, Linked(
                "Your personal key for uploading runs to your quicksilver account. Make one on your Account page. " +
                "It's kept for this Windows user only, not in the layout file.",
                "your Account page", "/account#livesplit"), ref row);
            key.Text = actions.LoadKey();
            key.TextChanged += (s, e) =>
            {
                actions.SaveKey(key.Text);
                keyPause.Stop();
                keyPause.Start();
            };
            layout.Controls.Add(key, 0, row);
            layout.SetColumnSpan(key, 2);
            var open = new Button { Text = "Get a key...", AutoSize = true };
            open.Click += (s, e) => OpenSite("/account#livesplit");
            layout.Controls.Add(open, 2, row);
            row++;
            Span(layout, keyState, ref row);

            Span(layout, Heading("Client.txt files"), ref row);
            Span(layout, Note(
                "Add the Client.txt of each Path of Exile install you play: PoE1 or PoE2, Steam or standalone. " +
                "They're remembered for this Windows user, and at each split only the one your game is writing to is read."), ref row);
            files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Span(layout, files, ref row);

            var add = new Button { Text = "Add a Client.txt...", AutoSize = true };
            add.Click += Add;
            var addRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            addRow.Controls.Add(add);
            Span(layout, addRow, ref row);
            // A separate step from listing files, so it gets its own heading and more room above.
            var earlier = Heading("Runs you played before");
            earlier.Margin = new Padding(3, 24, 3, 3);
            Span(layout, earlier, ref row);
            Span(layout, Linked(
                "This component only uploads runs while it's in your LiveSplit layout and LiveSplit is open. Your Client.txt still holds the runs you played before, often " +
                "going back months. Upload the whole file once on quicksilver, and those runs will show up alongside " +
                "your new ones, so you can see how far you've come.",
                "Upload the whole file once on quicksilver", "/upload"), ref row);

            status.Margin = new Padding(3, 12, 3, 3);
            Span(layout, status, ref row);

            Controls.Add(layout);
            refresh.Tick += (s, e) => status.Text = "Last upload: " + actions.ReadStatus();
            keyPause.Tick += (s, e) =>
            {
                keyPause.Stop();
                CheckKey();
            };
            refresh.Start();
            status.Text = "Last upload: " + actions.ReadStatus();

            // LiveSplit keeps this control between openings of Layout Settings: check again each time it shows.
            VisibleChanged += (s, e) =>
            {
                if (Visible) RefreshChecks();
            };
            RefreshChecks();
        }

        private Label Heading(string text) =>
            new Label { Text = text, AutoSize = true, Dock = DockStyle.Fill, Font = bold, Margin = new Padding(3, 12, 3, 3) };

        // AutoSize plus Dock.Fill in a table cell wraps the text to the page's width.
        private static Label Note(string text) =>
            new Label { Text = text, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 6) };

        /// <summary>A note whose <paramref name="link"/> words open that page of quicksilver in the browser.</summary>
        private static LinkLabel Linked(string text, string link, string page)
        {
            var label = new LinkLabel { Text = text, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 0, 3, 6) };
            label.Links.Clear();
            label.Links.Add(text.IndexOf(link, StringComparison.Ordinal), link.Length, page);
            label.LinkClicked += (s, e) => OpenSite((string)e.Link.LinkData);
            return label;
        }

        private static void OpenSite(string page)
        {
            try
            {
                System.Diagnostics.Process.Start(Sending.Site.Origin + page);
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
            {
                // No browser to open: nothing else to do.
            }
        }

        private static void Span(TableLayoutPanel layout, Control control, ref int row)
        {
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 3);
            row++;
        }

        /// <summary>Check the key with the site and every file on disk, as when the tab opens.</summary>
        internal void RefreshChecks()
        {
            Rebuild();
            CheckKey();
        }

        private void Rebuild()
        {
            files.SuspendLayout();
            foreach (Control c in files.Controls.Cast<Control>().ToList()) c.Dispose();
            files.Controls.Clear();
            files.RowStyles.Clear();
            var paths = actions.ReadPaths();
            int row = 0;
            if (paths.Count == 0)
            {
                var none = new Label { Text = "None yet. Add the Client.txt your game writes to.", AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText };
                files.Controls.Add(none, 0, 0);
                files.SetColumnSpan(none, 4);
                row = 1;
            }
            var now = actions.Now();
            foreach (var path in paths)
            {
                var result = actions.Check(path);
                var mark = new Label { Text = result.Ok ? "✓" : "✗", ForeColor = result.Ok ? Good : Bad, Font = bold, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 3, 0) };
                files.Controls.Add(mark, 0, row);
                files.Controls.Add(new Label { Text = ClientTxtFiles.Name(path), Font = bold, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 3, 0) }, 1, row);
                files.Controls.Add(new Label { Text = result.Text(now), ForeColor = result.Ok ? SystemColors.GrayText : Bad, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 3, 3, 0) }, 2, row);
                var remove = new Button { Text = "Remove", AutoSize = true, Anchor = AnchorStyles.Right };
                var p = path;
                remove.Click += (s, e) =>
                {
                    actions.SavePaths(actions.ReadPaths().Where(x => !string.Equals(x, p, StringComparison.OrdinalIgnoreCase)).ToList());
                    // Not inside this button's own click: rebuilding disposes it.
                    BeginInvoke((Action)Rebuild);
                };
                files.Controls.Add(remove, 3, row);
                files.SetRowSpan(remove, 2);
                var pathLabel = new Label { Text = path, AutoSize = true, Dock = DockStyle.Fill, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 0, 3, 6) };
                files.Controls.Add(pathLabel, 1, row + 1);
                files.SetColumnSpan(pathLabel, 2);
                row += 2;
            }
            files.RowCount = row;
            files.ResumeLayout();
        }

        private void Add(object sender, EventArgs e)
        {
            var saved = actions.ReadPaths();
            List<string> found;
            try
            {
                found = actions.Suggest();
            }
            catch (Exception)
            {
                found = new List<string>();
            }
            using (var dialog = new AddClientTxtDialog(found, actions.Check, actions.Now))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                actions.SavePaths(saved.Concat(dialog.Chosen).ToList());
            }
            Rebuild();
        }

        private void CheckKey()
        {
            var k = key.Text.Trim();
            int ask = ++keyCheck;
            if (k.Length == 0)
            {
                SetKeyState(SystemColors.GrayText, "Paste the key from your Account page on quicksilver.");
                return;
            }
            if (!KeyStore.LooksRight(k))
            {
                SetKeyState(Bad, "✗ That isn't a whole LiveSplit key. Copy it again from your Account page.");
                return;
            }
            SetKeyState(SystemColors.GrayText, "Checking the key...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Answer answer;
                try
                {
                    answer = actions.CheckKey(k);
                }
                catch (Exception)
                {
                    answer = new Answer { Status = 0 };
                }
                if (IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (ask != keyCheck) return;
                        if (answer.Ok) SetKeyState(Good, "✓ The key works.");
                        else if (answer.Status == 401) SetKeyState(Bad, "✗ " + Json.Message(answer.Body));
                        else if (answer.Status == 404) SetKeyState(SystemColors.GrayText, "The key looks right. quicksilver can't check keys yet.");
                        else if (answer.Status == 0) SetKeyState(SystemColors.GrayText, "Couldn't reach quicksilver to check the key.");
                        else SetKeyState(SystemColors.GrayText, "Couldn't check the key (" + answer.Status + ").");
                    }));
                }
                catch (InvalidOperationException)
                {
                    // Closed while the site answered.
                }
            });
        }

        private void SetKeyState(Color colour, string text)
        {
            keyState.ForeColor = colour;
            keyState.Text = text;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // A check that answered before there was a window to show it in: ask again.
            if (keyState.Text.StartsWith("Checking", StringComparison.Ordinal)) CheckKey();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                refresh.Dispose();
                keyPause.Dispose();
                bold.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

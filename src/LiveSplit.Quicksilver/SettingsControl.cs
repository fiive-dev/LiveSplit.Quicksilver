using System;
using System.Windows.Forms;

namespace LiveSplit.Quicksilver
{
    /// <summary>The Layout Settings tab: where Client.txt is, the LiveSplit key, and what was sent last. Built in code, no designer file.</summary>
    public class SettingsControl : UserControl
    {
        private readonly Settings settings;
        private readonly TextBox path = new TextBox();
        private readonly TextBox key = new TextBox { UseSystemPasswordChar = true };
        private readonly Label status = new Label { AutoSize = true, Dock = DockStyle.Fill };
        private readonly Func<string> readStatus;
        private readonly Timer refresh = new Timer { Interval = 1000 };

        internal SettingsControl(Settings settings, Func<string> readStatus, Action<string> saveKey)
        {
            this.settings = settings;
            this.readStatus = readStatus;

            // LiveSplit adds this control to its tab page as it is, without sizing it, so on its own it
            // would stay at the default 150 x 150 and squash everything. Filling the page fixes that.
            Dock = DockStyle.Fill;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(7) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            layout.Controls.Add(new Label { Text = "Client.txt:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            path.Dock = DockStyle.Fill;
            path.Text = settings.ClientTxtPath;
            path.TextChanged += (s, e) => this.settings.ClientTxtPath = path.Text;
            layout.Controls.Add(path, 1, 0);

            var browse = new Button { Text = "Browse...", AutoSize = true };
            browse.Click += Browse;
            layout.Controls.Add(browse, 2, 0);

            layout.Controls.Add(new Label { Text = "LiveSplit key:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            key.Dock = DockStyle.Fill;
            key.Text = Sending.KeyStore.Load();
            key.TextChanged += (s, e) => saveKey(key.Text);
            layout.Controls.Add(key, 1, 1);
            var open = new Button { Text = "Get a key...", AutoSize = true };
            open.Click += (s, e) => System.Diagnostics.Process.Start(Sending.Site.Origin + "/account#livesplit");
            layout.Controls.Add(open, 2, 1);

            var note = new Label
            {
                Text = "At each split, reset and finish, your new Client.txt lines go to quicksilver, with chat, whispers, " +
                       "other players' names and file paths taken out on this PC first. The key is kept for your Windows " +
                       "user only, not in the layout file.",
                // AutoSize plus Dock.Fill in a table cell wraps the text to the page's width.
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 9, 3, 6)
            };
            layout.Controls.Add(note, 0, 2);
            layout.SetColumnSpan(note, 3);

            layout.Controls.Add(status, 0, 3);
            layout.SetColumnSpan(status, 3);

            Controls.Add(layout);
            refresh.Tick += (s, e) => status.Text = "Last send: " + this.readStatus();
            refresh.Start();
            status.Text = "Last send: " + readStatus();
        }

        private void Browse(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog { Filter = "Client.txt|Client.txt|Text files|*.txt", FileName = path.Text })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    path.Text = dialog.FileName;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) refresh.Dispose();
            base.Dispose(disposing);
        }
    }
}

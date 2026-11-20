using System;
using System.Windows.Forms;

namespace LiveSplit.Quicksilver
{
    /// <summary>The Layout Settings tab: where Client.txt is. Built in code, no designer file.</summary>
    public class SettingsControl : UserControl
    {
        private readonly Settings settings;
        private readonly TextBox path = new TextBox();

        public SettingsControl(Settings settings)
        {
            this.settings = settings;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, AutoSize = true, Padding = new Padding(7) };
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

            var note = new Label
            {
                Text = "This version sends nothing. It only remembers where Client.txt is.",
                AutoSize = true,
                Anchor = AnchorStyles.Left
            };
            layout.Controls.Add(note, 0, 1);
            layout.SetColumnSpan(note, 3);

            Controls.Add(layout);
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
    }
}

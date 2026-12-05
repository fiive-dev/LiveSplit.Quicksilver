using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    /// <summary>
    /// Shows the settings tab the way LiveSplit's Layout Settings window does (1.8.33 and master:
    /// LayoutSettingsDialog.AddNewTab puts the control on a TabPage at 0,0 and never sizes it; the window is
    /// 504 x 636 inside, the tab control fills it less a 3 px margin). Checks nothing is squashed or cut off,
    /// and saves a picture to screenshots/ that CI keeps as the "screenshots" artifact.
    /// </summary>
    [Apartment(ApartmentState.STA)]
    public class SettingsTabTests
    {
        private const string SamplePath = @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\logs\Client.txt";

        [TestCase("Sent at 22:41:07.", "settings-tab.png")]
        [TestCase("Not sent (401): That LiveSplit key isn't known. Get a new one from your account page on quicksilver and paste it here.", "settings-tab-error.png")]
        public void TabFillsThePageAndShowsAllItsText(string status, string picture)
        {
            try
            {
                // LiveSplit turns this off at start, so labels measure and draw as they do there.
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (System.InvalidOperationException)
            {
                // Already set, or a window exists: the second case keeps the first setting.
            }
            using (var form = new Form { ClientSize = new Size(504, 636), Text = "Layout Settings", ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) })
            using (var tabs = new TabControl { Dock = DockStyle.Fill, Margin = new Padding(3) })
            {
                var settings = new Settings { ClientTxtPath = SamplePath };
                var control = new SettingsControl(settings, () => status, k => { });
                var page = new TabPage("Quicksilver");
                control.Location = new Point(0, 0);
                page.Controls.Add(control);
                page.AutoScroll = true;
                tabs.TabPages.Add(new TabPage("Layout"));
                tabs.TabPages.Add(page);
                tabs.SelectedTab = page;
                form.Padding = new Padding(3, 3, 3, 46);
                form.Controls.Add(tabs);
                form.Show();
                Application.DoEvents();

                Save(form, picture);

                var boxes = All(control).OfType<TextBox>().ToList();
                Assert.That(boxes, Has.Count.EqualTo(2));
                foreach (var box in boxes)
                {
                    Assert.That(box.Width, Is.GreaterThan(page.ClientSize.Width / 2), "a text box is squashed");
                }
                foreach (var c in All(control).Where(c => !(c is TableLayoutPanel)))
                {
                    var r = page.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                    Assert.That(r.Right, Is.LessThanOrEqualTo(page.ClientSize.Width), "'" + c.Text + "' runs off the right edge");
                }
                foreach (var label in All(control).OfType<Label>())
                {
                    var needed = label.GetPreferredSize(new Size(label.Width, 0)).Height;
                    Assert.That(label.Height, Is.GreaterThanOrEqualTo(needed), "'" + label.Text + "' is cut off");
                }
                form.Close();
                control.Dispose();
            }
        }

        private static System.Collections.Generic.IEnumerable<Control> All(Control root)
        {
            foreach (Control c in root.Controls)
            {
                yield return c;
                foreach (var inner in All(c)) yield return inner;
            }
        }

        private static void Save(Form form, string name)
        {
            var dir = Path.Combine(TestContext.CurrentContext.WorkDirectory, "screenshots");
            Directory.CreateDirectory(dir);
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                bitmap.Save(Path.Combine(dir, name), System.Drawing.Imaging.ImageFormat.Png);
            }
            TestContext.AddTestAttachment(Path.Combine(dir, name));
        }
    }
}

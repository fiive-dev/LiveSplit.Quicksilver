using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using LiveSplit.Quicksilver.Sending;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    /// <summary>
    /// Shows the settings tab the way LiveSplit's Layout Settings window does (1.8.33 and master:
    /// LayoutSettingsDialog.AddNewTab puts the control on a TabPage at 0,0 and never sizes it; the window is
    /// 504 x 636 inside, the tab control fills it less a 3 px margin), and the Add a Client.txt window. Checks
    /// nothing is squashed, runs off or is cut off, and saves a picture of each case to screenshots/, which CI
    /// keeps as the "screenshots" artifact and prints into its log.
    /// </summary>
    [Apartment(ApartmentState.STA)]
    public class SettingsTabTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 5, 22, 41, 0);
        private const string Poe2Steam = @"D:\SteamLibrary\steamapps\common\Path of Exile 2\logs\Client.txt";
        private const string Poe1Standalone = @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile\logs\Client.txt";
        private const string Poe1Steam = @"C:\Program Files (x86)\Steam\steamapps\common\Path of Exile\logs\Client.txt";
        private const string Poe2Standalone = @"C:\Program Files (x86)\Grinding Gear Games\Path of Exile 2\logs\Client.txt";
        private const string GoodKey = "qsk_abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQ";

        private static FileCheck Check(string path)
        {
            if (path == Poe2Steam) return new FileCheck { Ok = true, Written = Now.AddMinutes(-12) };
            if (path == Poe1Standalone) return new FileCheck { Ok = true, Written = Now.AddDays(-3) };
            if (path == Poe2Standalone) return new FileCheck { Ok = true, Written = new DateTime(2026, 3, 2) };
            return new FileCheck { Problem = "Not found" };
        }

        [OneTimeSetUp]
        public void TextLikeLiveSplit()
        {
            try
            {
                // LiveSplit turns this off at start, so labels measure and draw as they do there.
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (InvalidOperationException)
            {
                // A window exists already: the first setting stays.
            }
        }

        [TestCase("three files", "settings-tab.png")]
        [TestCase("reset key", "settings-tab-reset-key.png")]
        [TestCase("first time", "settings-tab-empty.png")]
        public void Tab_fills_the_page_and_shows_all_its_text(string setup, string picture)
        {
            var paths = setup == "first time" ? new List<string>() : new List<string> { Poe2Steam, Poe1Standalone, Poe1Steam };
            var actions = new SettingsActions
            {
                ReadPaths = () => paths.ToList(),
                SavePaths = p => paths = p,
                Check = Check,
                ReadStatus = () => setup == "reset key"
                    ? "Couldn't upload (401): This LiveSplit key no longer works. It may have been removed or replaced. Make a new one on your Account page (PoE2 · Steam)."
                    : setup == "first time" ? Status.NoFiles : "Last uploaded at 22:41:07 (PoE2 · Steam).",
                LoadKey = () => setup == "first time" ? "" : GoodKey,
                SaveKey = k => { },
                CheckKey = k => setup == "reset key"
                    ? new Answer { Status = 401, Body = "{\"message\":\"This LiveSplit key no longer works. It may have been removed or replaced. Make a new one on your Account page.\"}" }
                    : new Answer { Status = 200, Body = "{\"ok\":true}" },
                Now = () => Now
            };

            using (var form = new Form { ClientSize = new Size(504, 636), Text = "Layout Settings", ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) })
            using (var tabs = new TabControl { Dock = DockStyle.Fill })
            {
                var control = new SettingsControl(actions);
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
                Pump(() => All(control).OfType<Label>().Any(l => l.Text.StartsWith("✓ The key") || l.Text.StartsWith("✗") || l.Text.StartsWith("Paste")));

                Save(form, picture);

                var key = All(control).OfType<TextBox>().Single();
                Assert.That(key.Width, Is.GreaterThan(page.ClientSize.Width / 2), "the key box is squashed");
                var filesHeader = All(control).OfType<Label>().First(l => l.Text == "Client.txt files");
                Assert.That(key.PointToScreen(Point.Empty).Y, Is.LessThan(filesHeader.PointToScreen(Point.Empty).Y), "the key comes first");
                AssertFits(control, page.ClientSize.Width, page);
                if (setup == "three files")
                {
                    Assert.That(All(control).OfType<Label>().Count(l => l.Text == "✓"), Is.EqualTo(2));
                    Assert.That(All(control).OfType<Label>().Count(l => l.Text == "✗"), Is.EqualTo(1));
                    Assert.That(All(control).OfType<Label>().Any(l => l.Text == "Written 12 min ago"));
                    Assert.That(All(control).OfType<Label>().Any(l => l.Text == "✓ The key works."));
                }
                form.Close();
                control.Dispose();
            }
        }

        [TestCase(true, "add-client-txt.png")]
        [TestCase(false, "add-client-txt-none-found.png")]
        public void Add_window_lists_what_it_found_with_the_newest_ticked(bool found, string picture)
        {
            var suggestions = found ? new[] { Poe1Standalone, Poe2Steam, Poe2Standalone } : new string[0];
            using (var dialog = new AddClientTxtDialog(suggestions, Check, () => Now) { StartPosition = FormStartPosition.Manual, Location = new Point(-2000, -2000) })
            {
                dialog.Show();
                Pump(() => true);
                Save(dialog, picture);

                AssertFits(dialog, dialog.ClientSize.Width, dialog);
                if (found)
                {
                    var boxes = All(dialog).OfType<CheckBox>().ToList();
                    Assert.That(boxes, Has.Count.EqualTo(3));
                    Assert.That(boxes.Count(b => b.Checked), Is.EqualTo(1));
                    Assert.That(dialog.Chosen, Is.EqualTo(new[] { Poe2Steam }), "the most recently written one starts ticked");
                }
                else
                {
                    Assert.That(All(dialog).OfType<Button>().Any(b => b.Text == "Browse..."));
                    Assert.That(All(dialog).OfType<Button>().Single(b => b.Text == "Add").Enabled, Is.False);
                }
                dialog.Close();
            }
        }

        private static void AssertFits(Control root, int width, Control against)
        {
            foreach (var c in All(root).Where(c => c.Visible && !(c is TableLayoutPanel) && !(c is FlowLayoutPanel) && !(c is Panel)))
            {
                var r = against.RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                Assert.That(r.Right, Is.LessThanOrEqualTo(width), "'" + c.Text + "' runs off the right edge");
            }
            foreach (var label in All(root).OfType<Label>().Where(l => l.AutoSize))
            {
                var needed = label.GetPreferredSize(new Size(label.Width, 0)).Height;
                Assert.That(label.Height, Is.GreaterThanOrEqualTo(needed), "'" + label.Text + "' is cut off");
            }
        }

        private static void Pump(Func<bool> done)
        {
            var until = DateTime.UtcNow.AddSeconds(5);
            do
            {
                Application.DoEvents();
                Thread.Sleep(20);
            } while (!done() && DateTime.UtcNow < until);
            Application.DoEvents();
        }

        private static IEnumerable<Control> All(Control root)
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

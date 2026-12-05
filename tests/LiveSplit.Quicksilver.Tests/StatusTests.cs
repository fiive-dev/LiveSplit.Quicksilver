using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class StatusTests
    {
        [Test]
        public void With_no_files_it_asks_for_one()
        {
            Assert.That(Status.ForFiles(Status.Ready, false, null), Is.EqualTo(Status.NoFiles));
        }

        [Test]
        public void Adding_files_replaces_the_ask_at_once()
        {
            Assert.That(Status.ForFiles(Status.NoFiles, true, null), Is.EqualTo(Status.Ready));
        }

        [Test]
        public void Adding_files_back_shows_the_last_upload_again()
        {
            var last = "Last uploaded at 22:41:07 (PoE2 · Steam).";
            Assert.That(Status.ForFiles(Status.NoFiles, true, last), Is.EqualTo(last));
        }

        [Test]
        public void Other_lines_stay_while_files_are_listed()
        {
            Assert.That(Status.ForFiles("Waiting to reach quicksilver.", true, null), Is.EqualTo("Waiting to reach quicksilver."));
        }
    }
}

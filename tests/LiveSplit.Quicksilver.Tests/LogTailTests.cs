using System.IO;
using System.Text;
using NUnit.Framework;

namespace LiveSplit.Quicksilver.Tests
{
    public class LogTailTests
    {
        private string path;

        [SetUp]
        public void SetUp() => path = Path.GetTempFileName();

        [TearDown]
        public void TearDown() => File.Delete(path);

        private void Append(string text) => File.AppendAllText(path, text, new UTF8Encoding(false));

        [Test]
        public void ReadsOnlyLinesWrittenAfterStart()
        {
            Append("old line\r\n");
            var tail = LogTail.FromEnd(path);
            Append("2026/11/09 03:00:00 1 2 [INFO Client 1] : You have entered The Twilight Strand.\r\n");

            Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "2026/11/09 03:00:00 1 2 [INFO Client 1] : You have entered The Twilight Strand." }));
            Assert.That(tail.ReadNewLines(), Is.Empty);
        }

        [Test]
        public void WaitsForAHalfWrittenLine()
        {
            var tail = LogTail.FromEnd(path);
            Append("first\r\nsecond, still being wri");
            Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "first" }));

            Append("tten\r\n");
            Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "second, still being written" }));
        }

        [Test]
        public void StartsAgainWhenTheFileIsReplaced()
        {
            Append("a long line that makes the file longer than what replaces it\r\n");
            var tail = LogTail.FromEnd(path);
            File.WriteAllText(path, "new\r\n");
            Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "new" }));
        }

        [Test]
        public void ReadsWhileTheGameHoldsTheFileOpenForWriting()
        {
            using (var game = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            {
                var tail = LogTail.FromEnd(path);
                var bytes = Encoding.UTF8.GetBytes("written by the game\r\n");
                game.Write(bytes, 0, bytes.Length);
                game.Flush();
                Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "written by the game" }));
            }
        }

        [Test]
        public void KeepsNonEnglishText()
        {
            var tail = LogTail.FromEnd(path);
            Append("Вы вошли в область «Сумеречный берег».\r\n");
            Assert.That(tail.ReadNewLines(), Is.EqualTo(new[] { "Вы вошли в область «Сумеречный берег»." }));
        }

        [Test]
        public void MissingFileReadsNothing()
        {
            var tail = LogTail.FromEnd(Path.Combine(Path.GetTempPath(), "no-such-client.txt"));
            Assert.That(tail.ReadNewLines(), Is.Empty);
        }
    }
}

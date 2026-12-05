namespace LiveSplit.Quicksilver
{
    /// <summary>The line at the bottom of the settings tab, in full sentences a player can read on their own.</summary>
    internal static class Status
    {
        public const string NoFiles = "Add a Client.txt above, and your runs will upload to quicksilver at each split.";
        public const string Ready = "Ready. Nothing uploaded yet: your first upload happens at your next split, reset or finish.";

        /// <summary>
        /// The line once the list of files is known: asking for files while there are none, and never still
        /// asking once some are added (then the last upload's result, or Ready).
        /// </summary>
        public static string ForFiles(string current, bool hasFiles, string lastUpload)
        {
            if (!hasFiles) return NoFiles;
            return current == NoFiles ? lastUpload ?? Ready : current;
        }
    }
}

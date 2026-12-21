using System.Globalization;
using System.Text.RegularExpressions;

namespace TreeLightsWeb
{
    /// <summary>
    /// Changes to the LED coordinates file (Config/coordinates.csv) for when LEDs are cut out of the string: their rows
    /// are taken out and every LED after them is numbered down to close the gap. Each change first saves a copy of the
    /// file (in Config/CoordinateBackups), so it can be undone.
    /// </summary>
    public static partial class CoordinatesFileEditor
    {
        private static readonly object FileLock = new();

        /// <summary>A copy of the file saved before LEDs were removed: when, and which LEDs.</summary>
        public sealed record Backup(string FileName, DateTime SavedAt, int FirstRemoved, int CountRemoved);

        /// <summary>The result of removing LEDs: how many LEDs the file has now, and the copy saved before.</summary>
        public sealed record RemoveResult(int LedCount, Backup Backup);

        /// <summary>
        /// The text of a coordinates file with the LEDs numbered <paramref name="first"/> to
        /// <paramref name="first"/> + <paramref name="count"/> - 1 taken out, and the LEDs after them numbered down by
        /// <paramref name="count"/>. Everything else (the header, the other columns and their formatting, the line endings)
        /// stays as it was.
        /// </summary>
        public static string RemoveLeds(string csv, int first, int count)
        {
            if (count < 1) throw new ArgumentException("At least one LED has to be removed.");
            var newLine = csv.Contains("\r\n") ? "\r\n" : "\n";
            var lines = csv.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            var ledCount = CountLeds(lines);
            if (first < 0 || first + count > ledCount)
            {
                throw new ArgumentException(count == 1
                    ? $"There's no LED {first}: the coordinates file has LEDs 0 to {ledCount - 1}."
                    : $"LEDs {first} to {first + count - 1} aren't all in the coordinates file, which has LEDs 0 to {ledCount - 1}.");
            }

            var result = new List<string>(lines.Count);
            var position = 0; // the LED each data row is for (its place in the file, which is what's used, not its index column)
            foreach (var line in lines)
            {
                if (!IsLedRow(line))
                {
                    result.Add(line);
                    continue;
                }
                var led = position++;
                if (led >= first && led < first + count) continue;
                result.Add(led < first ? line : Renumber(line, led - count));
            }
            return string.Join(newLine, result);
        }

        /// <summary>How many LEDs a coordinates file has.</summary>
        public static int CountLeds(string csv) => CountLeds(csv.Split('\n'));

        private static int CountLeds(IEnumerable<string> lines) => lines.Count(IsLedRow);

        // (The same rule WledTreeClient uses when it reads the file: any non-blank line that isn't the header)
        private static bool IsLedRow(string line) => !string.IsNullOrWhiteSpace(line) && !line.Contains("index");

        /// <summary>The row with its first column (the LED's number) changed, keeping any spacing and brackets round it.</summary>
        private static string Renumber(string line, int newIndex) =>
            LeadingNumber().Replace(line, m => m.Groups[1].Value + newIndex.ToString(CultureInfo.InvariantCulture), 1);

        [GeneratedRegex(@"^(\s*\[?\s*)\d+")]
        private static partial Regex LeadingNumber();

        /// <summary>
        /// Removes LEDs from the coordinates file at <paramref name="path"/> (see <see cref="RemoveLeds(string, int, int)"/>),
        /// first saving a copy of it, and returns the new file's text with how many LEDs it has and the copy saved.
        /// </summary>
        public static (string Text, RemoveResult Result) RemoveLedsFromFile(string path, int first, int count)
        {
            lock (FileLock)
            {
                if (!File.Exists(path)) throw new FileNotFoundException("There's no coordinates file yet (process the tree's photos first).");
                var original = File.ReadAllText(path);
                var updated = RemoveLeds(original, first, count);

                var backupFolder = BackupFolder(path);
                Directory.CreateDirectory(backupFolder);
                var savedAt = DateTime.Now;
                var name = $"coordinates-{savedAt:yyyyMMdd-HHmmss-fff}-removed-{first}x{count}.csv";
                for (var n = 2; File.Exists(Path.Combine(backupFolder, name)); n++)
                {
                    name = $"coordinates-{savedAt:yyyyMMdd-HHmmss-fff}-{n}-removed-{first}x{count}.csv";
                }
                File.Copy(path, Path.Combine(backupFolder, name));

                WriteAtomically(path, updated);
                return (updated, new RemoveResult(CountLeds(updated), new Backup(name, savedAt, first, count)));
            }
        }

        /// <summary>The copies saved before LEDs were removed, newest first.</summary>
        public static List<Backup> Backups(string path)
        {
            var folder = BackupFolder(path);
            if (!Directory.Exists(folder)) return [];
            return Directory.GetFiles(folder, "coordinates-*-removed-*.csv")
                            .Select(f => ParseBackupName(Path.GetFileName(f)))
                            .OfType<Backup>()
                            .OrderByDescending(b => b.SavedAt).ThenByDescending(b => b.FileName.Length).ThenByDescending(b => b.FileName, StringComparer.Ordinal)
                            .ToList();
        }

        /// <summary>
        /// Puts back the newest saved copy (undoing the last removal), deletes that copy (so undoing again goes back one
        /// more), and returns the restored file's text and the copy that was used, or null if there's nothing to undo.
        /// </summary>
        public static (string Text, Backup Backup)? UndoLastRemoval(string path)
        {
            lock (FileLock)
            {
                var latest = Backups(path).FirstOrDefault();
                if (latest == null) return null;
                var backupPath = Path.Combine(BackupFolder(path), latest.FileName);
                var text = File.ReadAllText(backupPath);
                WriteAtomically(path, text);
                File.Delete(backupPath);
                return (text, latest);
            }
        }

        /// <summary>Where the copies are saved (Config/CoordinateBackups).</summary>
        public static string BackupFolder(string path) => Path.Combine(Path.GetDirectoryName(path)!, "CoordinateBackups");

        private static void WriteAtomically(string path, string text)
        {
            File.WriteAllText(path + ".tmp", text);
            File.Move(path + ".tmp", path, overwrite: true);
        }

        private static Backup? ParseBackupName(string name)
        {
            var match = BackupName().Match(name);
            if (!match.Success) return null;
            if (!DateTime.TryParseExact(match.Groups[1].Value, "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture, DateTimeStyles.None, out var savedAt)) return null;
            return new Backup(name, savedAt, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture));
        }

        [GeneratedRegex(@"^coordinates-(\d{8}-\d{6}-\d{3})(?:-\d+)?-removed-(\d+)x(\d+)\.csv$")]
        private static partial Regex BackupName();
    }
}

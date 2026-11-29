using System.IO;
using System.Text;

namespace PuzzleCore.Cli
{
    /// <summary>
    /// A record file's text for the commands that judge it: its bytes as UTF-8, exactly. A byte-order mark or another
    /// encoding stays in the text, as a server would receive it, rather than being taken off.
    /// </summary>
    internal static class RecordFile
    {
        public static string Read(string path) => Encoding.UTF8.GetString(File.ReadAllBytes(path));
    }
}

using System.IO;
using System.Text;
using System.Threading;

public static class TaskbarHeroRunLog
{
    private static readonly object WriterLock = new object();

    public static void AppendAllText(string path, string contents, Encoding encoding)
    {
        lock (WriterLock) {
            try {
                using (var output = OpenForAppend(path))
                using (var writer = new StreamWriter(output, encoding))
                    writer.Write(contents);
            }
            // A diagnostic file may be locked, read-only or full while the game is running.
            catch (IOException) { }
            catch (System.UnauthorizedAccessException) { }
        }
    }

    private static FileStream OpenForAppend(string path)
    {
        for (int attempt = 0; ; attempt++) {
            try {
                return new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            } catch (IOException error) {
                if ((error.HResult & 0xffff) != 32 || attempt >= 2) throw;
                // Retry opening only. Repeating a partially written line would duplicate it.
                Thread.Sleep(20);
            }
        }
    }
}

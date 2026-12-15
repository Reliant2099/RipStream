using Cutroom;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

internal static class NameTests
{
    const string id = "1B3d56_-901";
    const string canonical = "https://www.youtube.com/watch?v=" + id;
    static int count;
    static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        count++;
    }
    static void Main()
    {
        foreach (string link in new[] {
            canonical, canonical + "&list=AA&index=3", "  \t" + canonical + "\r\n",
            "https://M.YOUTUBE.com/watch?list=AA&v=" + id + "&x=foo",
            "http://www.youtube.com/live/" + id + "?foo",
            "youtu.be/" + id + "/?si=789", "www.youtube.com/shorts/" + id + "#fragment",
            "youtube.com/embed/" + id + "?autoplay=1", "https://music.youtube.com/watch?v=" + id,
            "https://www.youtube-nocookie.com/embed/" + id,
            "https://studio.youtube.com/video/" + id + "/edit?tracking=ignored",
            "//youtu.be/" + id, "https://youtu.be/" + id,
            "https://youtube.com/watch?v=1B3d56%5f%2d901"
        }) Assert(MediaNames.YouTube(link) == canonical, "Valid URL: " + link);

        foreach (string link in new[] {
            null, "", " ", id, "https://www.youtube.com/playlist?list=" + id,
            "https://example.com/watch?v=" + id, "https://www.youtube.com.example.com/watch?v=" + id,
            "https://youtube.com@abc.com/watch?v=" + id, "https://abc.com@youtube.com/watch?v=" + id,
            "https://www.youtube.com/redirect?q=" + canonical, "https://www.youtube.com/redirect?v=" + id,
            "https://www.youtube.com/watch?x=v=" + id, "https://www.youtube.com/watch#?v=" + id,
            "https://www.youtube.com/watch?v=a" + id, canonical + "&v=" + id, canonical + "/--",
            "https://youtu.be/" + id + "/abc", "https://youtu.be/" + id.Substring(1),
            "https://youtu.be/" + id + "\r\n--exec", "https://youtu.be/1234567890?",
            "https://youtube.com/shorts/../../watch?v=" + id, "https://youtube-nocookie.com/watch?v=" + id,
            "https://studio.youtube.com.example.org/video/" + id + "/edit",
            "https://studio.youtube.com/video/" + id + "/edit/extra",
            "https://studio.youtube.com/video/short/edit", "https://studio.youtube.com/watch?v=" + id,
            "https://studio.youtube.com/playlist/PL0123456789/edit",
            "https://m.youtube.com\\@x.com/watch?v=" + id, "ftp://youtu.be/" + id,
            "https://youtube.com/watch?v=0123456789%0a", "https://youtube.com/watch?v=" + new string('a',70000)
        }) Assert(MediaNames.YouTube(link) == null, "Invalid URL: " + link);

        foreach (string title in new[]{ "NUL", "Nul..hi", "CoN", "com1", "LPT\u00b9", "PrN.txt",
            "conout$.txt", "Con .avi", "LPT9.txt", "aux.mp4" })
            Assert(MediaNames.SafeTitle(title).StartsWith("_"), "Reserved title " + title);
        foreach (string title in new[]{ null, "", ".", " . .. ", "/:*?\"<>|\\", "\r\t\n", "\ud834" })
            Assert(MediaNames.SafeTitle(title) == "Untitled", "Blank title");
        string unicode = "caf\u00e9 \u4e16\u754c \ud83d\ude00";
        Assert(MediaNames.SafeTitle(unicode) == unicode, "Unicode");
        Assert(MediaNames.SafeTitle("A     |\tB:?..\t") == "A B", "Cleaning");
        Assert(MediaNames.SafeTitle(new string('x',119) + "\ud83d\ude00").Length == 119, "Surrogate");
        Assert(MediaNames.SafeTitle(new string('x',1000)).Length == 120, "Length");
        Assert(MediaNames.SafeTitle("file\u202etxt.exe") == "filetxt.exe", "Bidi");
        string root = Path.GetFullPath("tests-" + Guid.NewGuid().ToString("N").Substring(0,6));
        string temp = Path.Combine(root, ".working");
        Directory.CreateDirectory(temp);
        try {
            string testfile = Path.Combine(root, "Title.mp4");
            File.WriteAllText(testfile, "first");
            Directory.CreateDirectory(Path.Combine(root, "Title (2).mp4"));
            string[] outputs = new string[20];
            Parallel.For(0, outputs.Length, i => {
                string file = Path.Combine(temp, i + ".mp4");
                File.WriteAllText(file, i.ToString());
                outputs[i] = MediaNames.Publish(file, root, "Title", ".mp4");
            });
            Assert(File.ReadAllText(testfile) == "first", "Existing file lost");
            for (int i = 0; i < outputs.Length; i++)
            {
                Assert(File.ReadAllText(outputs[i]) == i.ToString(), "Race on duplicate");
                Assert(File.Exists(Path.Combine(root, "Title (" + (i + 3) + ").mp4")), "Numbering");
            }
            string input = Path.Combine(temp, "test.mp3");
            File.WriteAllText(input, "test");
            string path = MediaNames.Publish(input, root, "../..\\evil:file?.  ", ".mp3");
            Assert(Path.GetDirectoryName(path) == root && Path.GetFileName(path) == "evil file.mp3", "Traversal");
            Assert(!File.Exists(input), "Temp remains");
            string longPath = Path.Combine(root, new string('z', 226 - root.Length));
            Directory.CreateDirectory(longPath);
            for (int i=0; i<2; i++)
            {
                File.WriteAllText(input, "test");
                path = MediaNames.Publish(input, longPath, new string('m', 121), ".mp3");
                Assert(path.Length == 259 && File.Exists(path), "MAX_PATH");
            }
            try
            {
                MediaNames.Publish(input, root, "test", ".mp4:stream");
                throw new Exception("Extension accepted");
            }
            catch (ArgumentException) { count++; }
        } finally {
            if (Path.GetDirectoryName(root) == Environment.CurrentDirectory &&
                Path.GetFileName(root).StartsWith("tests-")) Directory.Delete(root, true);
        }
        Console.WriteLine(count + " checks passed");
    }
}

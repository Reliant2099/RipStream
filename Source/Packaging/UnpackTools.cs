// Setup-only .NET Framework 4.8 helper. Extract to fixed filenames, never
// archive-supplied paths. Inno verifies the input ZIPs and each output.
using System;
using System.IO;
using System.IO.Compression;

internal static class UnpackTools {
    static void Extract(string zip, params string[] tools) {
        using (var stream = File.OpenRead(zip))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Read)) {
            foreach (string name in tools) {
                ZipArchiveEntry found = null;
                foreach (var item in archive.Entries) {
                    if (!String.Equals(item.Name, name, StringComparison.Ordinal)) continue;
                    if (found != null) throw new InvalidDataException("Duplicate tool");
                    found = item;
                }
                if (found == null || found.Length <= 0 || found.Length > 160000000)
                    throw new InvalidDataException("Missing or oversized tool");
                using (var source = found.Open())
                using (var dest = File.Open(name, FileMode.CreateNew, FileAccess.Write)) {
                    source.CopyTo(dest);
                    if (dest.Length != found.Length) throw new InvalidDataException("Incomplete tool");
                }
            }
        }
    }

    static int Main() {
        try {
            Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);
            Extract("Deno.zip", "deno.exe");
            Extract("FFmpeg.zip", "ffmpeg.exe", "ffprobe.exe");
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }
}

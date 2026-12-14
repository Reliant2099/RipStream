using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Cutroom
{
    // One writer per output folder. Records describe completed files only.
    internal sealed class BatchStore : IDisposable
    {
        const string Journal = ".cutroom-batch-v1.tsv";
        const string Header = "# Cutroom batch index v1";
        static readonly Encoding Utf8 = new UTF8Encoding(false);
        static readonly Regex Key = new Regex(@"\A[A-Za-z][A-Za-z0-9_-]{0,39}:[A-Za-z0-9_.-]{1,150}\z");
        static readonly char[] Invalid = Path.GetInvalidFileNameChars();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly string folder;
        readonly object gate = new object();
        readonly Dictionary<string,Entry> byKey = new Dictionary<string,Entry>(StringComparer.Ordinal);
        readonly Dictionary<string,string> byFile = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        FileStream journal;
        bool writeFailed;

        sealed class Entry
        {
            public string FileName;
            public long Size, Stamp;
        }

        static bool Supported(string ext)
        {
            return ext == ".mp4" || ext == ".mkv" || ext == ".webm" ||
                ext == ".mp3" || ext == ".m4a" || ext == ".opus" || ext == ".mka";
        }

        public BatchStore(string folder)
        {
            if (String.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Choose a save folder.");
            var dest = new DirectoryInfo(Path.GetFullPath(folder));
            this.folder = dest.Parent == null ? dest.FullName : dest.FullName.TrimEnd('\\','/');
            if (this.folder.Length > 200) throw new PathTooLongException("Choose a shorter save folder for this batch.");
            dest.Create();
            string path = Path.Combine(this.folder,Journal);
            bool exists = File.Exists(path);
            if (exists && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Choose a folder without a linked RipStream index.");
            try
            {
                journal = new FileStream(path,exists ? FileMode.Open : FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read);
            }
            catch (IOException ex)
            {
                int code = ex.HResult & 0xffff;
                if (code == 32 || code == 33 || code == 80 || code == 183)
                    throw new IOException("Another batch is using this save folder. Choose another folder or wait for it to finish.",ex);
                throw;
            }
            try
            {
                if (journal.Length == 0)
                {
                    File.SetAttributes(path,File.GetAttributes(path) | FileAttributes.Hidden);
                    Append(Header);
                }
                else
                {
                    using (var reader = new StreamReader(journal,Utf8,false,4096,true))
                    {
                        if (reader.ReadLine() != Header)
                            throw new IOException("This folder contains an unrelated or damaged RipStream index. Choose another folder.");
                        string line;
                        while ((line = reader.ReadLine()) != null) ReadRecord(line);
                    }
                    // Separate any interrupted last record from the next completion.
                    journal.Seek(-1,SeekOrigin.End);
                    if (journal.ReadByte() != '\n') Append("");
                }
            }
            catch { Dispose(); throw; }
        }

        void Append(string line)
        {
            byte[] bytes = Utf8.GetBytes(line + "\n");
            journal.Write(bytes,0,bytes.Length);
            journal.Flush(true);
        }

        void ReadRecord(string line)
        {
            string[] parts = line.Split('\t');
            long size, stamp;
            if (parts.Length != 4 || !Key.IsMatch(parts[0]) ||
                !long.TryParse(parts[1],NumberStyles.None,Inv,out size) || size <= 0 ||
                !long.TryParse(parts[2],NumberStyles.None,Inv,out stamp) || stamp <= 0) return;
            string name = parts[3];
            if (name.Length > 255 || name.IndexOfAny(Invalid) >= 0 ||
                !Supported(Path.GetExtension(name)) || Path.Combine(folder,name).Length > 259) return;
            Track(parts[0],new Entry { FileName=name, Size=size, Stamp=stamp });
        }

        void Track(string key, Entry entry)
        {
            // A deleted file's title can subsequently be reused for a different ID.
            Entry old;
            string owner;
            if (byKey.TryGetValue(key,out old)) byFile.Remove(old.FileName);
            if (byFile.TryGetValue(entry.FileName,out owner)) byKey.Remove(owner);
            byKey[key] = entry;
            byFile[entry.FileName] = key;
        }

        public string Find(string key)
        {
            lock (gate)
            {
                if (journal == null) throw new ObjectDisposedException("BatchStore");
                if (key == null || !Key.IsMatch(key)) throw new ArgumentException("Invalid video identifier.","key");
                Entry record;
                if (!byKey.TryGetValue(key,out record)) return null;
                var file = new FileInfo(Path.Combine(folder,record.FileName));
                if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    file.Length != record.Size || file.LastWriteTimeUtc.Ticks != record.Stamp) return null;
                return file.FullName;
            }
        }

        public string Publish(string key,string stagedVideo,string title)
        {
            lock (gate)
            {
                string prior = Find(key);
                if (prior != null) return prior;
                if (writeFailed) throw new IOException("Couldn’t update the RipStream index. Check free disk space and folder permissions.");
                var input = new FileInfo(stagedVideo);
                var dir = input.Directory;
                string ext = input.Extension.ToLowerInvariant();
                if (!Supported(ext) || dir == null || dir.Parent == null ||
                    !String.Equals(dir.Parent.FullName,folder,StringComparison.OrdinalIgnoreCase) ||
                    !dir.Exists || (dir.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    !input.Exists || (input.Attributes & FileAttributes.ReparsePoint) != 0 || input.Length <= 0)
                    throw new IOException("The staged media file is missing, empty or outside the batch folder.");
                var record = new Entry { Size=input.Length, Stamp=input.LastWriteTimeUtc.Ticks };
                string path = MediaNames.Publish(input.FullName,folder,title,ext);
                record.FileName = Path.GetFileName(path);
                Track(key,record);
                try
                {
                    Append(key + "\t" + record.Size.ToString(Inv) + "\t" + record.Stamp.ToString(Inv) + "\t" + record.FileName);
                }
                catch (IOException ex)
                {
                    writeFailed = true;
                    throw new IOException("Saved " + record.FileName + ", but the RipStream index could not be updated. Check disk space.",ex);
                }
                return path;
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (journal == null) return;
                journal.Dispose();
                journal = null;
            }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Cutroom
{
    internal static class LocalQueueTests
    {
        static int checks;

        static void Check(bool condition, string detail)
        {
            if (!condition) throw new Exception(detail);
            checks++;
        }

        static void WriteWave(string path)
        {
            // A quarter second of silence. The output and input stay in the test directory.
            const int sampleRate=8000, bytes=4000;
            using (var file=new BinaryWriter(File.Create(path))) {
                file.Write(Encoding.ASCII.GetBytes("RIFF")); file.Write(36+bytes);
                file.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); file.Write(16);
                file.Write((short)1); file.Write((short)1); file.Write(sampleRate);
                file.Write(sampleRate*2); file.Write((short)2); file.Write((short)16);
                file.Write(Encoding.ASCII.GetBytes("data")); file.Write(bytes); file.Write(new byte[bytes]);
            }
        }

        static BatchSummary Run(BatchIndex index,string folder,string tools)
        {
            return BatchRun.Run(index,index.Items.Where(i=>i.Selected).ToArray(),folder,BatchFormat.MP3,tools,
                CancellationToken.None,(entry,i,state,message,percent)=>entry.Set(state,message));
        }

        static int Main(string[] args)
        {
            string tools=Path.GetFullPath(args[0]);
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(root);
            string wave=Path.Combine(root,"original.wav");
            WriteWave(wave);
            var original=new ReviewExport { Id="row-1",Title="Artist - Song",TrackTitle="Song",Artist="Artist",Number=3,LocalPath=wave };
            var repeated=new ReviewExport { Id="row-2",Title=original.Title,Number=7,LocalPath=wave };
            var index=BatchIndex.FromLocal(new[]{original,repeated});
            Check(index.Local && index.Link==null,"local-only mode");
            Check(index.Items.Select(i=>i.Number).SequenceEqual(new[]{3,7}) && index.Items.All(i=>i.Url==null && i.LocalPath==wave),"row order and source separation");
            var folder=index.Folder(root);
            Check(Path.GetDirectoryName(folder)==root && !Directory.Exists(folder),"preparing an export does not create a destination");
            var saved=Run(index,folder,tools);
            Check(saved.Saved==2 && saved.Failed==0 && !saved.Stopped,"encode both local copies");
            Check(index.Items[0].Details==Path.Combine(folder,original.Title+".mp3") &&
                index.Items[1].Details==Path.Combine(folder,original.Title+" (2).mp3"),"use reviewed titles and preserve duplicates");
            Check(index.Items.All(i=>File.Exists(i.Details) && new FileInfo(i.Details).Length>32),"verified MP3s published");
            var playlist = Path.Combine(folder, "Reviewed tracks.m3u8");
            var expected = new[] { "#EXTM3U", "./Artist - Song.mp3", "./Artist - Song (2).mp3" };
            Check(saved.Playlist==Path.GetFileName(playlist) && File.ReadAllLines(playlist).SequenceEqual(expected),
                "playlist uses published filenames in order with both repeated tracks");
            var metadata=new StringBuilder();
            var probe=new[]{"-v","error","-protocol_whitelist","file","-show_entries","format_tags=artist,title,track",
                "-of","default=noprint_wrappers=1","-i",index.Items[0].Details};
            var result=Runner.Run(Path.Combine(tools,"ffprobe.exe"),probe,root,CancellationToken.None,
                line=>metadata.AppendLine(line),null);
            string tags=metadata.ToString();
            Check(result==0 && tags.Contains("TAG:title=Song") && tags.Contains("TAG:artist=Artist") && tags.Contains("TAG:track=3"),
                "MP3 tags preserve reviewed title, artist and playlist position: "+tags);
            var again=Run(index,folder,tools);
            Check(again.Existing==2 && again.Saved==0,"unchanged files skipped");
            Check(again.Playlist==saved.Playlist && Directory.GetFiles(folder,"*.m3u8").Length==1,
                "matching retry reuses playlist");
            File.WriteAllText(playlist,"User playlist");
            var collision=Run(index,folder,tools);
            Check(collision.Playlist=="Reviewed tracks (2).m3u8" && File.ReadAllText(playlist)=="User playlist",
                "unrelated playlist is preserved");
            index.Items[0].Selected=false;
            var selection=Run(index,folder,tools);
            Check(File.ReadAllLines(Path.Combine(folder,selection.Playlist)).SequenceEqual(new[]{expected[0],expected[2]}),
                "unchecked track excluded even when already on disk");
            index.Items[0].Selected=true;
            var canceledFolder=Path.Combine(root,"canceled");
            using (var cancel=new CancellationTokenSource())
            {
                var canceled=BatchRun.Run(index,index.Items.ToArray(),canceledFolder,BatchFormat.MP3,tools,cancel.Token,
                    (entry,i,state,message,percent)=>{ if (state=="Saved") cancel.Cancel(); });
                Check(canceled.Stopped && canceled.Saved==1 && canceled.Playlist==null &&
                    Directory.GetFiles(canceledFolder,"*.m3u8").Length==0,"cancel keeps the MP3 without publishing an unfinished playlist");
            }
            var resumed=Run(index,canceledFolder,tools);
            Check(resumed.Existing==1 && resumed.Saved==1 && File.ReadAllLines(Path.Combine(canceledFolder,resumed.Playlist)).SequenceEqual(expected),
                "retry includes completed and newly encoded files in playlist order");
            original.LocalPath=Path.Combine(root,"replacement.wav");
            File.Copy(wave,original.LocalPath);
            var replacement=BatchIndex.FromLocal(new[]{original});
            Check(Run(replacement,folder,tools).Saved==1,"newly chosen file gets a new journal key");
            File.SetLastWriteTimeUtc(original.LocalPath,File.GetLastWriteTimeUtc(original.LocalPath).AddMinutes(-1));
            Check(Run(replacement,folder,tools).Saved==1,"changed source stamp does not reuse old export");
            original.Artist="Edited artist";
            var edited=BatchIndex.FromLocal(new[]{original});
            Check(Run(edited,folder,tools).Saved==1,"edited tags get a new journal key");
            try { ReviewExport.CheckFolder(@"\\server\share"); throw new Exception("UNC export folder accepted"); }
            catch(InvalidOperationException) { checks++; }

            var renamed=Path.Combine(root,"list.wav");
            File.WriteAllText(renamed,"ffconcat version 1.0\nfile 'original.wav'\n");
            original.LocalPath=renamed;
            var manifest=BatchIndex.FromLocal(new[]{original});
            var rejected=Run(manifest,folder,tools);
            Check(rejected.Failed==1 && rejected.Playlist==null,"a renamed list cannot read another file or publish an empty playlist");
            var special=new ReviewExport { Id="row-3", Title="#Rêve 東京",Number=4,LocalPath=wave };
            var partial=Run(BatchIndex.FromLocal(new[]{original,special,repeated}),folder,tools);
            var lines=File.ReadAllLines(Path.Combine(folder,partial.Playlist),new UTF8Encoding(false,true));
            Check(partial.Failed==1 && partial.Saved==1 && partial.Existing==1 &&
                lines.SequenceEqual(new[] {expected[0],"./#Rêve 東京.mp3",expected[2]}),
                "partial UTF-8 playlist includes only successful paths and protects a leading hash");
            Check(!Directory.GetFiles(folder,".playlist-*.tmp").Any(),"staging files cleaned up");
            foreach (var path in new[]{@"https://www.youtube.com/watch?v=aaaaaaaaaaa","https://example.test/song.wav",
                @"\\server\share\song.wav","file:///C:/song.wav","relative.wav",wave+":audio.wav",Path.Combine(root,"list.m3u8")}) {
                original.LocalPath=path;
                var blocked=BatchIndex.FromLocal(new[]{original}).Items[0];
                Check(!blocked.Eligible && !blocked.Selected && blocked.LocalPath==null && blocked.Url==null,"reject non-local or unsupported source "+path);
            }
            File.Delete(wave);
            var missing=Run(index,folder,tools);
            Check(missing.Failed==2 && missing.Saved==0 && !missing.Stopped,"missing local file cannot fall back to a URL or existing journal entry");
            Console.WriteLine("Local playlist MP3 queue checks passed " + checks);
            return 0;
        }
    }
}

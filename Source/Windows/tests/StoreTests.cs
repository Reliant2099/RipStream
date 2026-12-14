using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace Cutroom
{
    internal static class StoreTests
    {
        static int count;
        const string Key = "YouTube:BaW_jenozKc";
        static void Check(bool ok,string message)
        {
            if (!ok) throw new Exception(message);
            count++;
        }

        static void Reject<T>(Action action,string message) where T : Exception
        {
            try { action(); } catch (T) { count++; return; }
            throw new Exception("Should reject " + message);
        }

        static string Stage(string dir,string suffix,string value)
        {
            string name = Path.Combine(dir,Guid.NewGuid().ToString("N") + suffix);
            File.WriteAllText(name,value,new UTF8Encoding(false));
            return name;
        }

        static int Main()
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"batch-" + Guid.NewGuid().ToString("N").Substring(0,8));
            string folder = Path.Combine(root,"Exports & 日本語");
            string stage = Path.Combine(folder,".stage");
            Directory.CreateDirectory(stage);
            string original = Path.Combine(folder,"Title.mp4");
            File.WriteAllText(original,"user video");
            string first, second, index;
            var formats = new[] { ".mp4",".mkv",".webm",".m4a",".opus",".mka",".mp3" };
            var modes = new[] { "YouTubeMP4","YouTube","Vimeo","YouTubeAudio","TikTokAudio","VimeoAudio","YouTubeMP3" };
            var exports = new string[formats.Length];
            var store = new BatchStore(folder + Path.DirectorySeparatorChar);
            using (store)
            {
                Check(store.Find(Key) == null,"empty store");
                Reject<IOException>(()=> { using (var conflict = new BatchStore(folder)) {} },"a concurrent batch in one directory");
                foreach (string key in new[] {null,"", "bad", "https://example.com/a", "YouTube:a/b","YouTube:abc\txy","YouTube:q?secret","YouTube:123\r\n"})
                    Reject<ArgumentException>(()=>store.Find(key),"untrusted key");
                first = store.Publish(Key,Stage(stage,".MP4","first"),"Title");
                Check(first == Path.Combine(folder,"Title (2).mp4"),"duplicate suffix");
                Check(File.ReadAllText(original)=="user video","preserve existing media");
                Check(store.Find(Key)==first && store.Find("YouTube:baW_jenozKc")==null,"case-sensitive ID");
                string extra = Stage(stage,".mp4","do not publish twice");
                Check(store.Publish(Key,extra,"New title")==first && File.Exists(extra),"duplicate key retained only once");
                second=store.Publish("YouTube:other",Stage(stage,".mp4","second"),"Title");
                Check(second==Path.Combine(folder,"Title (3).mp4"),"distinct IDs same title");
                for (int i=0;i<formats.Length;i++)
                {
                    string name=store.Publish(modes[i]+":same.id_000",Stage(stage,formats[i],"file-"+i),"Media #α 🎵");
                    Check(Path.GetFileName(name)=="Media #α 🎵"+formats[i],"output format "+formats[i]);
                    exports[i]=name;
                }
                Reject<IOException>(()=>store.Publish("YouTube:bad",Stage(stage,".exe","bad"),"Test"),"arbitrary extension");
                Reject<IOException>(()=>store.Publish("YouTube:bad",Stage(stage,".mp4",""),"Test"),"empty media");
                Reject<IOException>(()=>store.Publish("YouTube:bad",original,"Test"),"published file as input");
                Reject<IOException>(()=>store.Publish("YouTube:bad",Stage(root,".mp4","outside"),"Test"),"outside folder");
                Check(File.Exists(original) && store.Find("YouTube:bad")==null,"failed jobs do not advance");
                string safe=store.Publish("Vimeo:77",Stage(stage,".mkv","safe"),@"..\..\CON:/?🔊");
                Check(Path.GetDirectoryName(safe)==folder && Path.GetFileName(safe).Contains("🔊"),"safe Unicode filename");
                index=Directory.GetFiles(folder,".cutroom-batch-*.tsv")[0];
                Check((File.GetAttributes(index) & FileAttributes.Hidden)!=0,"hidden index");
            }
            store.Dispose();
            Reject<ObjectDisposedException>(()=>store.Find(Key),"disposed store");
            string journal = File.ReadAllText(index);
            Check(!journal.Contains(folder) && !journal.Contains("http") && !journal.Contains(".stage"),"relative filenames only");
            File.AppendAllText(index,"YouTube:escape\t123\t456\t..\\gone.mp4\nbroken tail");
            using (var resumed=new BatchStore(folder))
            {
                Check(resumed.Find(Key)==first && resumed.Find("YouTube:other")==second,"resume completed files");
                for (int i=0;i<formats.Length;i++) Check(resumed.Find(modes[i]+":same.id_000")==exports[i],"independent formats");
                Check(resumed.Find("YouTube:escape")==null,"ignore invalid record");
                File.Move(first,Path.Combine(stage,"removed.mp4"));
                Check(resumed.Find(Key)==null,"missing media eligible again");
                string replacement=resumed.Publish("Vimeo:new-owner",Stage(stage,".mp4","first"),"Title");
                Check(first==replacement && resumed.Find(Key)==null,"reused title does not restore old ID");
                File.AppendAllText(second," changed");
                Check(resumed.Find("YouTube:other")==null,"changed file eligible again");
                var names=new string[12];
                Parallel.For(0,names.Length,i=> {
                    string value="TikTok:parallel"+i;
                    names[i]=resumed.Publish(value,Stage(stage,".webm",value),"Same");
                });
                for (int i=0;i<names.Length;i++) Check(File.ReadAllText(names[i])=="TikTok:parallel"+i,"parallel duplicate names");
            }
            using (var again = new BatchStore(folder))
            {
                Check(again.Find("Vimeo:new-owner")==first && again.Find(Key)==null,"reused title after restart");
                Check(again.Find("TikTok:parallel4")!=null,"read records after damaged tail");
            }
            string longFolder=Path.Combine(root,new string('z',199-root.Length));
            using (var deep=new BatchStore(longFolder))
            {
                string staging=Directory.CreateDirectory(Path.Combine(longFolder,".work")).FullName;
                for (int i=0;i<2;i++)
                {
                    string path = deep.Publish("Vimeo:"+i,Stage(staging,".webm","x"),new string('m',150));
                    Check(path.Length==259 && File.Exists(path),"MAX_PATH boundary");
                }
            }
            Reject<PathTooLongException>(()=>{ using (var tooLong=new BatchStore(longFolder+"z")) {} },"overlong folder");
            string unrelated=Path.Combine(root,Path.GetFileName(index));
            File.WriteAllText(unrelated,"unrelated file");
            Reject<IOException>(()=>{ using(var wrong=new BatchStore(root)) {} },"unrelated index");
            Check(File.ReadAllText(unrelated)=="unrelated file","unrelated index preserved");
            Console.WriteLine("Batch store checks passed " + count);
            return 0;
        }
    }
}

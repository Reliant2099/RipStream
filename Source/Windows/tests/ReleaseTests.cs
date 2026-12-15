using System;
using System.IO;
using System.Threading.Tasks;
using Cutroom;

static class ReleaseTests
{
    static int checks;
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }
    const string Newer = "{\"schema\":1,\"windows\":{\"version\":\"1.6.2\",\"build\":4,\"tag\":\"windows-1.6.2\"}}";
    static void Reject(string text)
    {
        try { ReleaseCheck.Parse(text); }
        catch (Exception) { checks++; return; }
        throw new Exception("Accepted invalid feed");
    }
    static void Main()
    {
        var newest = ReleaseCheck.Parse(Newer);
        Check(newest.Available && newest.Version == "1.6.2", "New build");
        Check(newest.Page == "https://github.com/Reliant2099/RipStream/releases/tag/windows-1.6.2", "Fixed origin");
        Check(!ReleaseCheck.Parse(Newer.Replace(":4,", ":3,")).Available, "Equal build");
        Check(!ReleaseCheck.Parse(Newer.Replace(":4,", ":2,")).Available, "No downgrade");
        Check(ReleaseCheck.Parse("{\"schema\":1,\"windows\":null}").Number == 0, "No build");
        Check(!ReleaseCheck.Parse("{\"schema\":1,\"macos\":{\"build\":999}}").Available, "Other platform");
        foreach (var tag in new[]{"android-4","windows-1/abc","windows-1..","windows-1.","windows-1#test",
            "windows-2%2f","http://example.test","windows-1\\n","windows-1?next=bad"})
            Reject(Newer.Replace("windows-1.6.2", tag));
        foreach (var number in new[]{"false","1.0","-1","0","2147483648","\"4\"","null"})
            Reject(Newer.Replace(":4,", ":" + number + ","));
        Reject(Newer.Replace("\"1.6.2\"", "\"2.0\\n\""));
        Reject(Newer.Replace("schema\":1", "schema\":2"));
        Reject(new string(' ', 16384) + Newer);
        Reject("<html>");
        Reject("{}");
        var cache = Path.Combine(Path.GetTempPath(), Guid.NewGuid()+".json");
        int calls = 0;
        Func<Task<string>> get = () => { calls++; return Task.FromResult(Newer); };
        try {
            Check(ReleaseCheck.Read(cache,false,get).Result.Available && calls == 1, "First launch");
            Check(ReleaseCheck.Read(cache,false,get).Result.Available && calls == 1, "Cached notice");
            Check(ReleaseCheck.Read(cache,true,get).Result.Available && calls == 2, "Manual override");
            File.SetLastWriteTimeUtc(cache,DateTime.UtcNow.AddHours(-25));
            Check(ReleaseCheck.Read(cache,false,get).Result.Available && calls == 3, "Expired");
            File.WriteAllText(cache,"broken");
            Check(ReleaseCheck.Read(cache,false,get).Result.Available && calls == 4, "Damaged cache");
            Check(ReleaseCheck.Read(cache,true,()=>{throw new IOException();}).Result == null, "Offline");
            Check(ReleaseCheck.Read(cache,false,get).Result == null && calls == 4, "Failure throttled");
            Check(ReleaseCheck.Read(cache,true,get).Result.Available && calls == 5, "Manual retry");
        } finally { File.Delete(cache); }
        Console.WriteLine(checks + " Windows update checks passed.");
    }
}

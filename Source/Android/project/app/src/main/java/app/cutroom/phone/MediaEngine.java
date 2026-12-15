package app.cutroom.phone;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.SharedPreferences;
import android.database.Cursor;
import android.net.Uri;
import android.os.Environment;
import android.provider.MediaStore;
import android.provider.MediaStore.MediaColumns;

import com.yausername.ffmpeg.FFmpeg;
import com.yausername.youtubedl_android.YoutubeDL;
import com.yausername.youtubedl_android.YoutubeDLException;
import com.yausername.youtubedl_android.YoutubeDLRequest;

import org.json.JSONObject;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.StringReader;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.UUID;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import kotlin.Unit;

/** A single foreground job. No browser session, external configuration or general URL extractor. */
public final class MediaEngine {
    public interface Listener { void update(String message, int percent); }

    private static final String FOLDER = Environment.DIRECTORY_DOWNLOADS + "/RipStream/";
    private static final String PREVIOUS_FOLDER = Environment.DIRECTORY_DOWNLOADS + "/Cutroom/";
    private static final String YT = "https://www.youtube.com/";
    private static final String VIDEO_ID = "[a-zA-Z0-9_-]{11}";
    private static final Pattern FACEBOOK = Pattern.compile("(?:(?:m|web)\\.)?facebook\\.com");
    private static final Pattern INSTAGRAM = Pattern.compile("(?:m\\.)?instagram\\.com");
    private static final Pattern INSTAGRAM_REEL = Pattern.compile(
            "(?:[a-zA-Z0-9_][a-zA-Z0-9_.]{0,29}/)?reels?/([a-zA-Z0-9_-]{1,100})");
    private static final Pattern TRANSFER = Pattern.compile("^CUTROOM\\s+(\\d+(?:\\.\\d+)?)%\\s+(\\S+)\\s+(\\S+)");
    private final Context app;
    private final ContentResolver resolver;
    private final SharedPreferences completed;
    private final File journal;
    private volatile boolean canceled;
    private volatile Thread worker;
    private volatile Process encoder;

    public MediaEngine(Context context) {
        app = context.getApplicationContext();
        resolver = app.getContentResolver();
        completed = app.getSharedPreferences("completed-v1", Context.MODE_PRIVATE);
        journal = new File(app.getNoBackupFilesDir(), "pending-save-v1");
    }

    public void cancel() {
        canceled = true;
        Process p = encoder;
        if (p != null) p.destroyForcibly();
        Thread t = worker;
        if (t != null) t.interrupt(); // The library destroys its process on interruption.
    }

    private void check() throws InterruptedException {
        if (canceled || Thread.currentThread().isInterrupted())
            throw new InterruptedException("Stopped. Completed files are in Download/RipStream.");
    }

    private static String param(URI uri, String key) {
        String query = uri.getRawQuery();
        if (query == null) return "";
        String value = null;
        for (String entry : query.split("&")) {
            if (entry.startsWith(key + "=")) {
                if (value != null) return "";
                value = entry.substring(key.length() + 1);
            }
        }
        return value == null ? "" : value;
    }

    // Pasted text and Android shares get the same local checks. Never open a link to identify it.
    private static URI webAddress(String input) {
        String text = input == null ? "" : input.trim();
        if (text.isEmpty() || text.length() > 8192 || text.contains("\\")) return null;
        if (!text.contains("://")) text = "https://" + text;
        URI uri;
        try { uri = URI.create(text); } catch (IllegalArgumentException e) { return null; }
        if (uri.getHost() == null || !uri.getHost().equalsIgnoreCase(uri.getRawAuthority())
                || !uri.getScheme().matches("(?i)https?")) return null;
        return uri;
    }

    private static String host(URI uri) {
        return uri.getHost().toLowerCase(Locale.ROOT).replaceFirst("^www\\.", "");
    }

    private static String path(URI uri) {
        return uri.getPath().replaceFirst("^/", "").replaceFirst("/$", "");
    }

    static String shareHint(String input) {
        URI uri = webAddress(input);
        return uri == null ? null : shareHint(host(uri), path(uri));
    }

    private static String shareHint(String host, String path) {
        String route = path.toLowerCase(Locale.ROOT);
        if (host.equals("fb.watch") || (FACEBOOK.matcher(host).matches() && route.startsWith("share/"))) {
            String item = route.startsWith("share/r/") ? "Reel" : "video";
            return "This is a Facebook share link. Open it in Brave or another browser. When the " + item
                    + " loads, copy the URL from the address bar and tap Paste here.";
        }
        if (INSTAGRAM.matcher(host).matches()) {
            if (route.equals("direct") || route.startsWith("direct/"))
                return "This link opens an Instagram chat. Open the Reel itself, tap Share or ⋯, then Copy link. Tap Paste here.";
            // A share code can look like a username followed by /reel/. Reject it before matching.
            if (route.startsWith("share/"))
                return "This is a short Instagram link. Open it in a browser and copy the address of the individual Reel or post. Tap Paste here.";
            if (route.equals("reels") || route.equals("reel"))
                return "This link opens Instagram Reels. On the Reel you want, tap Share or ⋯, then Copy link. Tap Paste here.";
        }
        if (host.equals("vm.tiktok.com") || host.equals("vt.tiktok.com")
                || (host.equals("tiktok.com") && path.startsWith("t/")))
            return "This is a short TikTok link. Open it in a browser, copy the full video address and tap Paste here.";
        return null;
    }

    // Rebuild every link from validated components, dropping trackers and unneeded query fields.
    static String normalize(String input, boolean batch) {
        IllegalArgumentException invalid = new IllegalArgumentException(batch
                ? "Paste a public YouTube channel or playlist link."
                : "Open one video and use Share or Copy link. For a YouTube channel or playlist, choose Channel or playlist.");
        URI uri = webAddress(input);
        if (uri == null) throw invalid;
        String host = host(uri);
        String path = path(uri);
        String hint = shareHint(host, path);
        if (hint != null) throw new IllegalArgumentException(hint);
        String video = param(uri, "v");
        boolean shortLink = host.equals("youtu.be");
        if (shortLink || host.matches("(?:(?:m|music)\\.)?youtube\\.com|youtube-nocookie\\.com")) {
            if (shortLink) {
                if (!path.matches(VIDEO_ID)) throw invalid;
                video = path;
            } else if (path.matches("(?:embed|shorts|live|v)/" + VIDEO_ID)) {
                video = path.substring(path.indexOf('/') + 1);
            } else if (path.equals("playlist") || path.equals("embed/videoseries")) {
                video = "";
            } else if (!path.equals("watch")) {
                if (!batch) throw invalid;
                String base = path.replaceFirst("/(?:videos|shorts|streams|featured)$", "");
                if (base.matches("(?:@|user/|c/)[\\p{L}\\p{M}\\p{N}_.\\-·]{1,160}|channel/UC[\\w-]{22}")
                        && !base.endsWith("/.") && !base.endsWith("/.."))
                    return URI.create(YT + base).toASCIIString();
                throw invalid;
            }
            if (batch) {
                String list = param(uri, "list");
                if (list.matches("(?:PL|UU|FL|UL|TL|PU|OLAK5uy_|EC|VL|MPREb_)[a-zA-Z0-9_-]{6,164}"))
                    return YT + "playlist?list=" + list;
            } else if (video.matches(VIDEO_ID)) return YT + "watch?v=" + video;
            throw invalid;
        }
        boolean facebook = FACEBOOK.matcher(host).matches();
        boolean instagram = INSTAGRAM.matcher(host).matches();
        if (batch) {
            if (facebook || instagram)
                throw new IllegalArgumentException("Choose One video for Facebook and Instagram links.");
            throw invalid;
        }
        if (facebook) {
            if (path.equals("watch") && video.matches("[0-9]{1,30}"))
                return "https://www.facebook.com/watch/?v=" + video;
            if (path.matches("reels?/[0-9]{1,30}"))
                return "https://www.facebook.com/reel/" + path.substring(path.indexOf('/') + 1);
            if (path.matches("[a-zA-Z0-9_.-]+/videos/[0-9]{1,30}") && !path.startsWith("."))
                return "https://www.facebook.com/" + path;
            throw new IllegalArgumentException("Open one Facebook video or Reel and copy the link from your browser’s address bar.");
        }
        if (instagram) {
            if (path.matches("(?:p|tv)/[a-zA-Z0-9_-]{1,100}"))
                return "https://www.instagram.com/" + path + "/";
            Matcher reel = INSTAGRAM_REEL.matcher(path);
            if (reel.matches() && !reel.group(1).equals("audio"))
                return "https://www.instagram.com/reel/" + reel.group(1) + "/";
            throw new IllegalArgumentException("Open the Instagram Reel or post and tap ⋯ → Copy link or Share to → Copy link. The address bar may point to the feed.");
        }
        if (host.matches("(?:m\\.)?tiktok\\.com") && path.matches("@[a-zA-Z0-9_.-]+/video/[0-9]{1,30}"))
            return "https://www.tiktok.com/" + path;
        if (host.matches("(?:mobile\\.)?(?:twitter|x)\\.com") && path.matches("[a-zA-Z0-9_]+/status/[0-9]{1,30}"))
            return "https://x.com/" + path;
        if (host.equals("vimeo.com") && path.matches("[0-9]{1,30}")) return "https://vimeo.com/" + path;
        if (host.equals("player.vimeo.com") && path.matches("video/[0-9]{1,30}"))
            return "https://player.vimeo.com/" + path;
        throw invalid;
    }

    private static YoutubeDLRequest request(String link) {
        String host = URI.create(link).getHost();
        String extractor = host.contains("youtube") ? "youtube:tab,youtube:playlist,youtube"
                : host.contains("facebook") ? "facebook,facebook:reel"
                : host.contains("instagram") ? "instagram"
                : host.contains("tiktok") ? "tiktok" : host.equals("x.com") ? "twitter" : "vimeo";
        return new YoutubeDLRequest(link)
                .addOption("--ignore-config").addOption("--no-plugin-dirs")
                .addOption("--no-cookies-from-browser").addOption("--no-remote-components")
                .addOption("--use-extractors", extractor).addOption("--color", "never")
                .addOption("--socket-timeout", "20").addOption("--retries", "2")
                .addOption("--extractor-retries", "2").addOption("--encoding", "utf-8");
    }

    public static final class Plan {
        public final String url;
        public final List<String> titles;
        final List<String> ids;
        final OwnerArchive.Index archive;
        final List<OwnerArchive.Entry> recordings;
        final String playlist;

        private Plan(String url, List<String> titles, List<String> ids) {
            this.url = url;
            this.titles = java.util.Collections.unmodifiableList(titles);
            this.ids = java.util.Collections.unmodifiableList(ids);
            archive=null; recordings=null; playlist=null;
        }
        Plan(OwnerArchive.Index index,String name) {
            archive=index; playlist=name; url="";
            recordings=name==null?index.all:index.playlists.get(name);
            if(recordings==null) throw new IllegalArgumentException("Select a playlist in this export.");
            List<String> names=new ArrayList<>(), keys=new ArrayList<>();
            for(OwnerArchive.Entry entry:recordings) {
                names.add(entry.title); keys.add(entry.key);
            }
            this.titles=java.util.Collections.unmodifiableList(names);
            this.ids=java.util.Collections.unmodifiableList(keys);
        }
    }

    Plan previewFiles(List<Uri> documents, Listener listener) throws Exception {
        worker=Thread.currentThread();
        try {
            check();
            listener.update("Reading your files and matching playlists…",0);
            OwnerArchive.Index index=OwnerArchive.scan(app,documents);
            check();
            if(index.all.isEmpty()) throw new IOException("No recordings found. Include the ZIP parts containing videos.");
            return new Plan(index,null);
        } finally { worker=null; }
    }

    static final class BatchResult {
        int saved, skipped;
        final Set<String> failed = new LinkedHashSet<>();
        String hint = "";

        void fail(String id, String reason) {
            failed.add(id);
            hint = reason;
        }

        String summary() {
            if (failed.isEmpty() && saved == 0) return "All " + skipped + " already saved.";
            String counts = saved + " saved, " + skipped + " already on disk, " + failed.size() + " failed.";
            if (failed.isEmpty()) return counts + "  Downloads • RipStream";
            String status = saved + skipped == 0 ? "All recordings failed. " : "Batch incomplete. ";
            return status + counts + " " + hint + " Only failed titles are selected for retry.";
        }
    }

    private BatchResult importSelected(Plan list,boolean[] checked,int format,Listener listener) throws Exception {
        worker=Thread.currentThread();
        try {
            check();
            if(format<0 || format>3) throw new IllegalArgumentException("Choose a format.");
            BatchResult batch=new BatchResult();
            final List<OwnerArchive.Entry> needed=new ArrayList<>();
            Set<String> included=new LinkedHashSet<>();
            for(int i=0;i<checked.length;i++) {
                if(!checked[i])continue;
                check();
                OwnerArchive.Entry entry=list.recordings.get(i);
                if(!included.add(entry.key))continue;
                if(!entry.loose() && alreadySaved(format+":"+entry.key)) batch.skipped++;
                else needed.add(entry);
            }
            if(included.isEmpty()) throw new IllegalArgumentException("Choose at least one recording.");
            if(!needed.isEmpty() && format!=0) prepare(listener);
            final int[] position={0};
            OwnerArchive.stream(app,needed,(entry,input)->{
                check();
                int n=++position[0];
                String label=n+" of "+needed.size()+"  ·  ";
                int p=(n-1)*100/needed.size();
                listener.update(label+"Reading "+entry.title,p);
                if(!entry.extension.matches("\\.[A-Za-z0-9]{1,10}")) throw new IOException("Unsupported media file type.");
                File temp=new File(app.getCacheDir(),"cutroom-"+UUID.randomUUID());
                if(!temp.mkdir())throw new IOException("Check available storage.");
                try {
                    File original=new File(temp,"upload"+entry.extension.toLowerCase(Locale.ROOT));
                    MessageDigest digest=entry.loose()?MessageDigest.getInstance("SHA-256"):null;
                    try(OutputStream target=new java.io.FileOutputStream(original)) {
                        byte[] buffer=new byte[131072];
                        long copied=0;
                        for(int read;(read=input.read(buffer))!=-1;) {
                            check();
                            if(copied%(8*1024*1024)<buffer.length && temp.getUsableSpace()<32L*1024*1024)
                                throw new IOException("Free up space on the phone and try again.");
                            if(digest!=null)digest.update(buffer,0,read);
                            target.write(buffer,0,read);copied+=read;
                        }
                    }
                    check();
                    if(original.length()<32)throw new MediaFailure("Empty recording.");
                    String key=format+":"+entry.key;
                    if(digest!=null) {
                        String fingerprint=hex(digest.digest());
                        String contentKey=key+":"+fingerprint;
                        // Only original copies from 0.4 can be compared byte for byte.
                        if(alreadySaved(contentKey) || (format==0 && matchesOriginal(key,fingerprint))) {
                            batch.skipped++;
                            return;
                        }
                        key=contentKey;
                    }
                    if(format!=0)listener.update(label+"Converting "+entry.title,p);
                    File result=format==0?original:convert(original,format);
                    check();
                    listener.update(label+"Saving "+entry.title,p);
                    publish(result,safeTitle(entry.title),key);
                    batch.saved++;
                } catch(MediaFailure failed) { batch.fail(entry.key,"Try Original file or check the recording."); }
                finally {
                    File[] files=temp.listFiles();
                    if(files!=null) for(File child:files)if(child.isFile())child.delete();
                    temp.delete();
                }
            });
            check();
            return batch;
        } finally { worker=null; }
    }

    private static Plan parsePlan(String url, String result) throws Exception {
        List<String> ids = new ArrayList<>();
        List<String> titles = new ArrayList<>();
        Set<String> seen = new LinkedHashSet<>();
        try (BufferedReader reader = new BufferedReader(new StringReader(result))) {
            String line;
            int rows = 0;
            while ((line = reader.readLine()) != null) {
                if (Thread.currentThread().isInterrupted()) throw new InterruptedException("Preview stopped.");
                if (!line.startsWith("{")) continue;
                if (++rows > 10000) throw new IOException("For more than 10,000 entries, use smaller playlists.");
                JSONObject item = new JSONObject(line);
                String id = item.optString("id");
                String title = item.isNull("title") ? "" : item.optString("title").trim();
                if (!id.matches(VIDEO_ID)
                        || item.optString("live_status").matches("is_live|is_upcoming|post_live")
                        || item.optString("availability").matches("private|premium_only|subscriber_only|needs_auth")
                        || title.matches("(?i)\\[?(?:(?:private|deleted|unavailable) video|video unavailable)\\]?")
                        || !seen.add(id)) continue;
                ids.add(id);
                titles.add(title.isEmpty() || title.equals("NA") ? "YouTube " + id : title.replaceAll("\\s+", " "));
            }
        }
        if (ids.isEmpty()) throw new IOException("No public recordings found. Check the link or try again later.");
        return new Plan(url, titles, ids);
    }

    private void prepare(Listener listener) throws Exception {
        check();
        listener.update("Preparing RipStream…", 0);
        try {
            YoutubeDL.getInstance().init(app);
            FFmpeg.getInstance().init(app);
        } catch (Exception e) {
            throw new IOException("Could not prepare the media tools. Check free space and restart RipStream.");
        }
        check();
    }

    public Plan preview(String link, Listener listener) throws Exception {
        String url = normalize(link, true);
        worker = Thread.currentThread();
        try {
            prepare(listener);
            listener.update("Finding public recordings…", 0);
            YoutubeDLRequest req = request(url).addOption("--yes-playlist")
                    .addOption("--flat-playlist").addOption("--lazy-playlist").addOption("--simulate")
                    .addOption("--playlist-end", "10001")
                    .addOption("--print", "%(.{id,title,live_status,availability})j");
            String result = YoutubeDL.getInstance().execute(req, null, false, null).getOut();
            check();
            return parsePlan(url, result);
        } catch (YoutubeDLException e) {
            check();
            throw new IOException("Could not read this collection. Check the public link and your connection.");
        } finally {
            worker = null;
        }
    }

    BatchResult run(String link, boolean batch, int format, Listener listener) throws Exception {
        if (batch) {
            Plan plan = preview(link, listener);
            boolean[] all = new boolean[plan.ids.size()];
            Arrays.fill(all, true);
            return runSelected(plan, all, format, listener);
        } else {
            return process(Arrays.asList(normalize(link, false)), null, format, listener);
        }
    }

    BatchResult runSelected(Plan plan, boolean[] selected, int format, Listener listener) throws Exception {
        if (plan == null || selected == null || selected.length != plan.ids.size())
            throw new IllegalArgumentException("Preview the channel or playlist again.");
        if(plan.archive!=null) return importSelected(plan,selected,format,listener);
        List<String> items = new ArrayList<>();
        List<String> titles = new ArrayList<>();
        for (int i = 0; i < selected.length; i++) if (selected[i]) {
            items.add(plan.ids.get(i));
            titles.add(plan.titles.get(i));
        }
        if (items.isEmpty()) throw new IllegalArgumentException("Select at least one recording.");
        return process(items, titles, format, listener);
    }

    private BatchResult process(List<String> items, List<String> titles, int format, Listener listener) throws Exception {
        boolean batch = titles != null;
        if (format < 0 || format > 3) throw new IllegalArgumentException("Choose a format.");
        worker = Thread.currentThread();
        try {
            prepare(listener);
            BatchResult outcome = new BatchResult();
            long lastSkip = 0;
            for (int i = 0; i < items.size(); i++) {
                check();
                String item = items.get(i);
                String key = batch ? format + ":" + item : null;
                if (batch && alreadySaved(key)) {
                    outcome.skipped++;
                    long now = System.nanoTime();
                    if (outcome.skipped == 1 || i + 1 == items.size() || now - lastSkip >= 500000000L) {
                        listener.update("Checked " + (i + 1) + " of " + items.size() + "  ·  " + outcome.skipped
                                + " already saved", Math.min(99, (i + 1) * 100 / items.size()));
                        lastSkip = now;
                    }
                    continue;
                }
                String prefix = batch ? (i + 1) + " of " + items.size() + "  ·  " : "";
                final int position = i;
                Listener progress = (msg, pct) -> listener.update(prefix + msg,
                        (position * 100 + Math.min(99, pct)) / items.size());
                if (batch && (outcome.saved > 0 || !outcome.failed.isEmpty())) {
                    progress.update("Waiting 5 seconds between downloads…", 0);
                    Thread.sleep(5000);
                }
                try {
                    download(batch ? YT + "watch?v=" + item : item, key,
                            batch ? titles.get(i) : null, format, progress);
                    outcome.saved++;
                } catch (YoutubeDLException e) {
                    check();
                    String details = String.valueOf(e.getMessage()).toLowerCase(Locale.ROOT);
                    if (details.contains("no space left")) throw new IOException("Free up storage and try again.");
                    if (details.contains("429") || details.contains("rate-limit"))
                        throw new IOException("The site asked RipStream to slow down. Resume later.");
                    if (details.contains("timed out") || details.contains("network is unreachable") || details.contains("failed to resolve"))
                        throw new IOException("Check the internet connection and try again.");
                    String issue = "The site did not provide this recording. Check public access and try again.";
                    if (!batch) throw new IOException(issue);
                    outcome.fail(item, issue);
                } catch (MediaFailure e) {
                    if (!batch) throw e;
                    outcome.fail(item, e.getMessage());
                }
            }
            check();
            return outcome;
        } finally {
            worker = null;
        }
    }

    private static class MediaFailure extends IOException {
        MediaFailure(String message) { super(message); }
    }

    // The library's default percent parser requires a numeric ETA. A tagged line works
    // during unknown ETAs too, and avoids counting a video-only stream as a whole file.
    static int transferProgress(String line, boolean audioOnly) {
        Matcher m = TRANSFER.matcher(line);
        if (!m.find()) return -1;
        float fraction = Math.min(1f, Float.parseFloat(m.group(1)) / 100f);
        if (!audioOnly && m.group(2).equals("none")) return 65 + (int)(15 * fraction);
        if (!audioOnly && m.group(3).equals("none")) return (int)(65 * fraction);
        return (int)(80 * fraction);
    }

    private void download(String url, String key, String previewTitle, int format, Listener listener) throws Exception {
        File dir = new File(app.getCacheDir(), "cutroom-" + UUID.randomUUID());
        if (!dir.mkdir()) throw new IOException("Check available storage.");
        try {
            check();
            listener.update("Getting recording details…", 0);
            YoutubeDLRequest req = request(url)
                    .addOption("--no-playlist").addOption("--playlist-items", "1")
                    .addOption("--match-filters", "!is_live & !is_upcoming")
                    .addOption("--abort-on-unavailable-fragments").addOption("--no-overwrites")
                    .addOption("-f", format >= 2 ? "ba/b" : "bv*+ba/b/bv")
                    .addOption("-S", format >= 2 ? "quality,channels,abr,asr" : "res,fps,hdr:12,quality,channels,abr,asr")
                    .addOption("--merge-output-format", "mkv")
                    .addOption("-o", new File(dir, "source.%(ext)s").getAbsolutePath())
                    .addOption("--print", "after_move:%(.{title,filepath,id})j")
                    .addOption("--no-simulate").addOption("--quiet").addOption("--newline")
                    .addOption("--progress").addOption("--progress-delta", "0.8")
                    .addOption("--progress-template", "download:CUTROOM %(progress._percent_str)s %(info.vcodec)s %(info.acodec)s");
            String result = YoutubeDL.getInstance().execute(req, null, false, (pct, eta, line) -> {
                int progress = transferProgress(line, format >= 2);
                if (!canceled && progress >= 0) listener.update("Downloading…", progress);
                return Unit.INSTANCE;
            }).getOut();
            check();
            JSONObject metadata = null;
            for (String row : result.split("\n")) {
                if (row.startsWith("{")) metadata = new JSONObject(row);
            }
            if (metadata == null) throw new MediaFailure("This recording is unavailable or still live.");
            File input = new File(metadata.optString("filepath")).getCanonicalFile();
            if (!dir.getCanonicalFile().equals(input.getParentFile()) || !input.getName().matches("source\\.[a-zA-Z0-9]+")
                    || !input.isFile() || input.length() < 32)
                throw new MediaFailure("No complete media file was returned.");
            String title = safeTitle(previewTitle == null || previewTitle.equals("YouTube " + metadata.optString("id"))
                    ? metadata.optString("title", "Recording") : previewTitle);
            listener.update((format == 1 || format == 3 ? "Converting " : "Packaging ") + title, 82);
            File media = convert(input, format);
            check();
            listener.update("Saving " + title, 95);
            publish(media, title, key);
        } finally {
            // Only remove plain temporary files in this job's private directory.
            File[] files = dir.listFiles();
            if (files != null) for (File f : files) if (f.isFile()) f.delete();
            dir.delete();
        }
    }

    private File convert(File source, int mode) throws Exception {
        String[] extensions;
        switch (mode) {
            case 0: extensions = new String[]{"mp4", "mkv"}; break;
            case 1: extensions = new String[]{"mp4"}; break;
            case 2: extensions = new String[]{"m4a", "opus", "mka"}; break;
            default: extensions = new String[]{"mp3"};
        }
        for (String ext : extensions) {
            check();
            File output = new File(source.getParentFile(), "result." + ext);
            File nativeDir = new File(app.getApplicationInfo().nativeLibraryDir);
            List<String> cmd = new ArrayList<>(Arrays.asList(new File(nativeDir, "libffmpeg.so").getAbsolutePath(),
                    "-nostdin", "-v", "error", "-n", "-abort_on", "empty_output",
                    "-protocol_whitelist", "file", "-i", source.getAbsolutePath(),
                    "-map_metadata", "-1", "-map_chapters", "-1"));
            if (mode < 2) cmd.addAll(Arrays.asList("-map", "0:V:0", "-map", "0:a:0?"));
            else cmd.addAll(Arrays.asList("-map", "0:a:0", "-vn"));
            if (mode == 1) {
                cmd.addAll(Arrays.asList("-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-threads", "2",
                        "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-pix_fmt", "yuv420p",
                        "-c:a", "aac", "-ac", "2", "-b:a", "192k"));
            } else if (mode == 3) {
                cmd.addAll(Arrays.asList("-c:a", "libmp3lame", "-b:a", "320k", "-ar", "48000", "-ac", "2"));
            } else cmd.addAll(Arrays.asList("-c", "copy"));
            cmd.add(output.getAbsolutePath());
            ProcessBuilder process = new ProcessBuilder(cmd).directory(source.getParentFile()).redirectErrorStream(true);
            // Match the private native library layout installed by YoutubeDL and FFmpeg 0.18.1.
            File packages = new File(app.getNoBackupFilesDir(), "youtubedl-android/packages");
            process.environment().put("LD_LIBRARY_PATH", packages + "/python/usr/lib:" + packages + "/ffmpeg/usr/lib");
            Process p = process.start();
            encoder = p;
            try {
                check();
                boolean full = false;
                try (InputStream errors = p.getInputStream()) {
                    byte[] block = new byte[4096];
                    for (int n; (n = errors.read(block)) >= 0;) {
                        check();
                        if (new String(block, 0, n, StandardCharsets.UTF_8).contains("No space left")) full = true;
                    }
                }
                int exit = p.waitFor();
                check();
                if (full) throw new IOException("Free up storage and try again.");
                if (exit == 0 && output.length() > 32) return output;
            } finally {
                if (p.isAlive()) p.destroyForcibly();
                encoder = null;
            }
        }
        throw new MediaFailure(mode >= 2 ? "No usable audio track." : "Cannot convert this video. Try another format.");
    }

    static String safeTitle(String raw) {
        String text = raw.replaceAll("[\\p{Cc}\\p{Cf}\\\\/:*?\"<>|]+", " ")
                .replaceAll("\\s+", " ").replaceFirst("^[. ]+", "");
        int end = 0, bytes = 0;
        while (end < text.length()) {
            int cp = text.codePointAt(end);
            bytes += cp < 128 ? 1 : cp < 2048 ? 2 : cp < 65536 ? 3 : 4;
            if (bytes > 180) break;
            end += Character.charCount(cp);
        }
        String name = text.substring(0, end).replaceFirst("[. ]+$", "");
        if (name.isEmpty()) return "Recording";
        return name.matches("(?i)(?:con|prn|aux|nul|com\\d|lpt\\d)(?:\\..*)?") ? "_" + name : name;
    }

    private static String mime(String ext) {
        switch (ext) {
            case ".mp4": return "video/mp4";
            case ".mkv": return "video/x-matroska";
            case ".m4a": return "audio/mp4";
            case ".opus": return "audio/opus";
            case ".mka": return "audio/x-matroska";
            case ".mp3": return "audio/mpeg";
            default:
                String type=android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(ext.substring(1));
                return type!=null && (type.startsWith("video/")||type.startsWith("audio/")) ? type : "application/octet-stream";
        }
    }

    private static String hex(byte[] bytes) {
        StringBuilder out = new StringBuilder(bytes.length * 2);
        for (byte b : bytes) out.append(Character.forDigit((b >>> 4) & 15, 16)).append(Character.forDigit(b & 15, 16));
        return out.toString();
    }

    private String digest(Uri destination) throws Exception {
        MessageDigest digest = MessageDigest.getInstance("SHA-256");
        try (InputStream input = resolver.openInputStream(destination)) {
            if (input == null) throw new IOException("Cannot verify the file in Downloads. Try again later.");
            byte[] block = new byte[128 * 1024];
            for (int n; (n = input.read(block)) >= 0;) {
                check();
                digest.update(block, 0, n);
            }
        }
        return hex(digest.digest());
    }

    private boolean matchesOriginal(String key, String fingerprint) throws Exception {
        if (!alreadySaved(key)) return false;
        Uri previous = Uri.parse(completed.getString(key, "").split("\n", 2)[0]);
        return fingerprint.equals(digest(previous));
    }

    private void remember(Uri dest, String key, long count) throws IOException {
        if (key == null) return;
        String mark;
        try {
            mark = stamp(dest, count);
        } catch (IOException e) {
            throw new IOException("File saved. Retry when Downloads is available to repair batch history.", e);
        }
        if (mark == null || !completed.edit().putString(key, dest + "\n" + count + "\n" + mark).commit())
            throw new IOException("File saved. Free up space and retry to repair batch history.");
    }

    private static final String[] COLUMNS = { MediaColumns.SIZE, MediaColumns.DATE_MODIFIED, MediaColumns.DISPLAY_NAME,
            MediaColumns.IS_PENDING, MediaColumns.RELATIVE_PATH, MediaColumns.OWNER_PACKAGE_NAME };

    // A worker runs this before every job, including retries. A successful publish
    // may have outlived the process that was about to record batch completion.
    void recover() throws Exception {
        check();
        PendingSave.cleanScratch(app.getCacheDir());
        if (!journal.exists()) return;
        worker = Thread.currentThread();
        try {
            PendingSave save = PendingSave.read(journal);
            boolean pending;
            try (Cursor c = resolver.query(save.destination, COLUMNS, null, null, null)) {
                if (c == null) throw new IOException("Cannot check Downloads. Retry later.");
                if (!c.moveToFirst() || !FOLDER.equals(c.getString(4)) || !app.getPackageName().equals(c.getString(5))) {
                    // A removed, moved or reassigned row must never be deleted or claimed.
                    Files.delete(journal.toPath());
                    return;
                }
                pending = c.getInt(3) == 1;
            }
            if (pending) {
                if (resolver.delete(save.destination, MediaColumns.IS_PENDING + "=1", null) != 1)
                    throw new IOException("Could not clear the unfinished save. Retry later.");
            } else if (save.key != null && !save.digest.isEmpty() && save.digest.equals(digest(save.destination))) {
                remember(save.destination, save.key, save.bytes);
            }
            Files.delete(journal.toPath());
        } finally {
            worker = null;
        }
    }

    private void publish(File file, String title, String key) throws Exception {
        if (journal.exists()) throw new IOException("An earlier save needs recovery. Restart this job.");
        String ext = file.getName().substring(file.getName().lastIndexOf('.'));
        ContentValues values = new ContentValues();
        values.put(MediaColumns.DISPLAY_NAME, title + ext);
        values.put(MediaColumns.MIME_TYPE, mime(ext));
        values.put(MediaColumns.RELATIVE_PATH, FOLDER);
        values.put(MediaColumns.IS_PENDING, 1);
        Uri dest = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values);
        if (dest == null) throw new IOException("Could not create a file in Downloads.");
        boolean publishing = false;
        try {
            new PendingSave(dest, key, file.length(), "").write(journal);
            MessageDigest digest = MessageDigest.getInstance("SHA-256");
            long count = 0;
            try (InputStream in = new FileInputStream(file); OutputStream out = resolver.openOutputStream(dest, "w")) {
                if (out == null) throw new IOException("Could not write to Downloads.");
                byte[] buffer = new byte[128 * 1024];
                for (int n; (n = in.read(buffer)) >= 0;) {
                    check();
                    out.write(buffer, 0, n);
                    digest.update(buffer, 0, n);
                    count += n;
                }
            }
            check();
            if (count != file.length() || count == 0) throw new IOException("The file was incomplete.");
            new PendingSave(dest, key, count, hex(digest.digest())).write(journal);
            check();
            values.clear();
            values.put(MediaColumns.IS_PENDING, 0);
            // A provider can finish the update and then throw. Reconcile on the
            // next job instead of deleting a possibly finished recording.
            publishing = true;
            if (resolver.update(dest, values, null, null) != 1) throw new IOException("Could not finish saving.");
            remember(dest, key, count);
            Files.delete(journal.toPath());
        } finally {
            if (!publishing && resolver.delete(dest, MediaColumns.IS_PENDING + "=1", null) == 1)
                Files.deleteIfExists(journal.toPath());
        }
    }

    private boolean alreadySaved(String key) throws IOException {
        String[] record = completed.getString(key, "").split("\n", 3);
        if (record.length != 3 || !PendingSave.isDownload(record[0])) return false;
        try { return record[2].equals(stamp(Uri.parse(record[0]), Long.parseLong(record[1]))); }
        catch (NumberFormatException e) { return false; }
    }

    private String stamp(Uri uri, long bytes) throws IOException {
        String unavailable = "Cannot verify an earlier save in Downloads. Retry later to avoid a duplicate.";
        try (Cursor c = resolver.query(uri, COLUMNS, null, null, null)) {
            // An empty cursor confirms removal. A failed query tells us nothing.
            if (c == null) throw new IOException(unavailable);
            if (!c.moveToFirst() || c.getLong(0) != bytes || bytes < 1
                    || c.getInt(3) != 0
                    || (!FOLDER.equals(c.getString(4)) && !PREVIOUS_FOLDER.equals(c.getString(4)))
                    || !app.getPackageName().equals(c.getString(5))) return null;
            return c.getLong(1) + ":" + c.getString(2);
        } catch (RuntimeException inaccessible) {
            throw new IOException(unavailable, inaccessible);
        }
    }
}


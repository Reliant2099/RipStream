package app.cutroom.phone;

import android.content.ContentResolver;
import android.content.Context;
import android.database.Cursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import org.apache.commons.compress.archivers.zip.ZipArchiveEntry;
import org.apache.commons.compress.archivers.zip.ZipFile;

import java.io.*;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.channels.FileChannel;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.text.Normalizer;
import java.util.*;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.zip.CRC32;

/** Reads only picker-granted documents. A ZIP member's name is never used as a disk path. */
final class OwnerArchive {
    private static final int MAX_FILES=50000, MAX_MEDIA=20000, MAX_ROWS=180000;
    private static final long MAX_CSV=32L<<20, MAX_MEDIA_BYTES=512L<<30;
    private static final Pattern VIDEO=Pattern.compile("\\.(?:mp4|mov|webm|mkv|avi|wmv|flv|mpg|mpeg|3gp|3g2|m4v|mts|m2ts|ts|mxf|ogv|vob|hevc|dv|f4v|mpv|qt|asf|m2v|mpe|m1v)$");
    private static final Pattern VIDEO_ID=Pattern.compile("[A-Za-z0-9_-]{11}");
    private static final Pattern TAGGED=Pattern.compile("(?:^|\\s)\\[([A-Za-z0-9_-]{11})\\]$");
    private static final String BIG="This export is too large to index. Choose fewer files or export smaller groups.";
    private static final String BAD="Cannot read this ZIP. Download the complete Takeout ZIP and try again.";
    private static final String CHANGED="This file changed after preview. Select the files again.";
    private static void check() throws InterruptedIOException {
        if(Thread.currentThread().isInterrupted()) throw new InterruptedIOException("Import stopped.");
    }
    interface Sink { void accept(Entry e,InputStream data) throws Exception; }

    static final class Entry {
        final String title, extension, key;
        private final Source source;
        private final String path;
        private final long bytes, crc;
        private Entry(Source source,String path,String title,String extension,long bytes,long crc,String key){
            this.source=source;this.path=path;this.title=title;this.extension=extension;
            this.bytes=bytes;this.crc=crc;this.key=key;
        }
        private Entry withTitle(String title){return new Entry(source,path,title,extension,bytes,crc,key);}
        // A document provider may reuse a URI for different contents of the same size.
        // ZIP members already include the CRC and declared length in the entry key.
        boolean loose(){return path==null;}
    }
    static final class Index {
        final List<Entry> all;
        final Map<String,List<Entry>> playlists;
        final String note;
        private Index(List<Entry> all,Map<String,List<Entry>> lists,String note){
            this.all=Collections.unmodifiableList(all);playlists=Collections.unmodifiableMap(lists);this.note=note;
        }
    }
    private static final class Source {
        final Uri uri;
        final String name;
        final long size;
        Source(ContentResolver resolver,Uri uri) throws IOException {
            if(uri==null || !"content".equals(uri.getScheme())) throw new IOException("Select files using the Android file picker.");
            this.uri=uri;
            String label=null; long bytes=-1;
            try(Cursor c=resolver.query(uri,new String[]{OpenableColumns.DISPLAY_NAME,OpenableColumns.SIZE},null,null,null)){
                if(c!=null && c.moveToFirst()){
                    int n=c.getColumnIndex(OpenableColumns.DISPLAY_NAME),s=c.getColumnIndex(OpenableColumns.SIZE);
                    if(n>=0 && !c.isNull(n)) label=c.getString(n);
                    if(s>=0 && !c.isNull(s)) bytes=c.getLong(s);
                }
            }
            if(label==null||label.length()==0) label=uri.getLastPathSegment();
            name=label==null?"":label.substring(label.lastIndexOf('/')+1);
            size=bytes;
        }
        InputStream open(Context ctx)throws IOException{
            InputStream in=ctx.getContentResolver().openInputStream(uri);
            if(in==null)throw new IOException("Could not open the selected file.");
            return in;
        }
    }

    // Reject unbounded central directories before a ZIP reader allocates one object per member.
    private static ByteBuffer read(FileChannel channel,long position,int count)throws IOException{
        if(position<0 || position>channel.size()-count)throw new IOException(BAD);
        ByteBuffer data=ByteBuffer.allocate(count).order(ByteOrder.LITTLE_ENDIAN);
        channel.position(position);
        while(data.hasRemaining()){
            check();
            if(channel.read(data)<=0)throw new IOException(BAD);
        }
        return data;
    }
    private static void directoryLimit(FileChannel c)throws IOException{
        long end=c.size();
        int length=(int)Math.min(65557,end);
        ByteBuffer b=read(c,end-length,length);
        int offset=length-22;
        for(;offset>=0;offset--)
            if(b.getInt(offset)==0x06054b50 && offset+22+(b.getShort(offset+20)&65535)==length)break;
        if(offset<0)throw new IOException(BAD);
        long count=b.getShort(offset+10)&65535,bytes=b.getInt(offset+12)&0xffffffffL;
        long locator=end-length+offset-20;
        if(locator>=0){
            ByteBuffer loc=read(c,locator,20);
            if(loc.getInt(0)==0x07064b50) {
                ByteBuffer zip64=read(c,loc.getLong(8),56);
                if(zip64.getInt(0)!=0x06064b50)throw new IOException(BAD);
                count=zip64.getLong(32); bytes=zip64.getLong(40);
            }
        }
        if(count<0 || count>MAX_FILES || bytes<0 || bytes>(24L<<20)) throw new IOException(BIG);
        c.position(0);
    }
    private static final class Archive implements Closeable {
        private final Source source;
        private FileInputStream input;
        private File scratch;
        private ZipFile zip;
        Archive(Context ctx,Source source)throws IOException {
            this.source=source;
            try {
                // Local documents allow random access. Pipe-only providers require one bounded
                // temporary copy, recycled as soon as this source is closed.
                try {
                    ParcelFileDescriptor fd=ctx.getContentResolver().openFileDescriptor(source.uri,"r");
                    if(fd!=null) {
                        input=new ParcelFileDescriptor.AutoCloseInputStream(fd);
                        if(input.getChannel().size()==0) throw new IOException(BAD);
                        input.getChannel().position(0);
                    }
                } catch(IOException | UnsupportedOperationException ignored){
                    if(input!=null)input.close();
                    input=null;
                }
                if(input==null){
                    check();
                    File cache=ctx.getCacheDir();
                    long budget=Math.min(64L<<30,cache.getUsableSpace()-(256L<<20));
                    if(budget<1 || source.size>budget)throw new IOException("Save the ZIP locally on this phone, then choose it again.");
                    scratch=File.createTempFile("cutroom-import-", ".zip",cache);
                    try(InputStream in=source.open(ctx);OutputStream out=new FileOutputStream(scratch)){
                        byte[] block=new byte[131072]; int n;
                        while((n=in.read(block))!=-1){
                            check();
                            if((budget-=n)<0)throw new IOException("Save the ZIP locally on this phone, then choose it again.");
                            out.write(block,0,n);
                        }
                    }
                    input=new FileInputStream(scratch);
                }
                directoryLimit(input.getChannel());
                zip=ZipFile.builder().setSeekableByteChannel(input.getChannel()).setIgnoreLocalFileHeader(true).get();
            } catch(IOException | RuntimeException | Error e){close();throw e;}
        }
        @Override public void close(){
            if(zip!=null)try{zip.close();}catch(IOException ignored){}
            if(input!=null)try{input.close();}catch(IOException ignored){}
            if(scratch!=null)scratch.delete();
        }
        private InputStream member(ZipArchiveEntry ze,long limit)throws IOException{
            if(ze.isDirectory() || ze.isUnixSymlink() || !(ze.getMethod()==0 || ze.getMethod()==8) ||
               !zip.canReadEntryData(ze) || ze.getSize()<0 || ze.getSize()>limit || ze.getCrc()<0)
                throw new IOException("Unsupported, encrypted or oversized file in this export.");
            return new Verified(zip.getInputStream(ze),ze.getSize(),ze.getCrc(),limit);
        }
    }
    // Check the length and checksum before returning EOF to the caller.
    private static final class Verified extends InputStream {
        final InputStream in;
        final long size,crc,limit;
        final CRC32 checksum=new CRC32();
        final byte[] one=new byte[1];
        long count;
        Verified(InputStream in,long size,long crc,long limit) {
            this.in=in;this.size=size;this.crc=crc;this.limit=limit;
        }
        @Override public int read()throws IOException { return read(one,0,1)<0?-1:one[0]&255; }
        @Override public int read(byte[] data,int start,int length)throws IOException{
            check();
            int n=in.read(data,start,length);
            if(n<0) {
                if((size>=0 && count!=size) || (crc>=0 && checksum.getValue()!=crc)) throw new IOException(CHANGED);
            } else {
                count+=n;
                if(count>limit || (size>=0 && count>size))throw new IOException("One file is larger than its declared size.");
                if(crc>=0)checksum.update(data,start,n);
            }
            return n;
        }
        @Override public void close()throws IOException{in.close();}
    }

    static Index scan(Context ctx,List<Uri> sources)throws Exception {
        if(sources==null || sources.isEmpty())throw new IOException("Choose a Takeout ZIP or your saved videos.");
        if(sources.size()>MAX_MEDIA)throw new IOException(BIG);
        OwnerArchive data=new OwnerArchive();
        for(Uri uri:new LinkedHashSet<>(sources)) {
            check();
            Source source=new Source(ctx.getContentResolver(),uri);
            String file=source.name.toLowerCase(Locale.ROOT);
            if(file.endsWith(".zip") || "application/zip".equals(ctx.getContentResolver().getType(uri))){
                try(Archive archive=new Archive(ctx,source)){data.scanZip(archive);}
            } else if(file.endsWith(".csv")) {
                try(InputStream in=new Verified(source.open(ctx),source.size,-1,MAX_CSV)){data.metadata(source.name,in);}
            } else if(VIDEO.matcher(file).find())data.video(source,null,source.name,source.size,-1);
        }
        return data.finish();
    }

    static void stream(Context ctx,List<Entry> selected,Sink sink)throws Exception {
        Archive active=null;
        try{
            for(Entry item:selected) {
                check();
                if(active!=null && active.source!=item.source){active.close();active=null;}
                if(item.path==null) {
                    try(InputStream in=new Verified(item.source.open(ctx),item.bytes,-1,MAX_MEDIA_BYTES)){
                        sink.accept(item,in);
                    }
                } else {
                    if(active==null)active=new Archive(ctx,item.source);
                    ZipArchiveEntry entry=active.zip.getEntry(item.path);
                    if(entry==null || entry.getCrc()!=item.crc || entry.getSize()!=item.bytes)throw new IOException(CHANGED);
                    try(InputStream in=active.member(entry,MAX_MEDIA_BYTES)){sink.accept(item,in);}
                }
            }
        } finally {if(active!=null)active.close();}
    }

    private final List<Entry> videos=new ArrayList<>();
    private final Map<String,String> titles=new HashMap<>();
    private final Map<String,LinkedHashSet<String>> memberships=new LinkedHashMap<>();
    private final Set<String> keys=new HashSet<>();
    private int files,rows;
    private long csvBudget=MAX_CSV;

    private void scanZip(Archive archive)throws Exception{
        Enumeration<ZipArchiveEntry> entries=archive.zip.getEntries();
        Set<String> paths=new HashSet<>();
        while(entries.hasMoreElements()){
            check();
            if(++files>MAX_FILES)throw new IOException(BIG);
            ZipArchiveEntry member=entries.nextElement();
            if(member.isDirectory() || member.isUnixSymlink())continue;
            String path=member.getName();
            if(path.length()>2048 || path.startsWith("/") || path.indexOf('\\')>=0 ||
                path.indexOf(':')>=0 || path.indexOf('\0')>=0 || path.contains("//") ||
                path.startsWith("../") || path.startsWith("./") || path.contains("/../") || path.contains("/./"))
                throw new IOException("Unsafe path in this ZIP. Choose an unmodified Takeout export.");
            String[] pieces=path.split("/");
            int at=pieces[0].equalsIgnoreCase("takeout")?1:0;
            if(pieces.length!=at+3)continue;
            String root=pieces[at].toLowerCase(Locale.ROOT);
            if(!(root.equals("youtube") || (root.startsWith("youtube ") && root.contains("youtube music"))))continue;
            String folder=pieces[at+1].toLowerCase(Locale.ROOT);
            String label=pieces[at+2],name=label.toLowerCase(Locale.ROOT);
            if(!paths.add(path))throw new IOException("Duplicate filename in this export. Choose another ZIP.");
            if(name.endsWith(".csv") && (folder.equals("video metadata") || folder.equals("playlists") ||
                    folder.equals("videos") || folder.equals("uploads"))){
                if(member.getSize()>csvBudget)throw new IOException(BIG);
                try(InputStream in=archive.member(member,csvBudget)){metadata(label,in);}
            } else if((folder.equals("videos") || folder.equals("uploads") || folder.equals("video media"))
                    && VIDEO.matcher(name).find()) {
                if(member.getSize()<=0 || member.getSize()>MAX_MEDIA_BYTES ||
                        !archive.zip.canReadEntryData(member) || (member.getMethod()!=0 && member.getMethod()!=8))
                    throw new IOException("An exported recording is empty, too large or encrypted.");
                video(archive.source,path,label,member.getSize(),member.getCrc());
            }
        }
    }
    private void video(Source source,String path,String label,long size,long crc)throws Exception{
        if(size==0 || size>MAX_MEDIA_BYTES) throw new IOException("An imported recording is empty or too large.");
        if(videos.size()>=MAX_MEDIA || label.length()>2048)throw new IOException(BIG);
        int dot=label.lastIndexOf('.');
        String name=clean(label.substring(0,dot));
        String extension=label.substring(dot).toLowerCase(Locale.ROOT);
        String identity=(path==null?source.uri.toString()+'\0'+source.name:path)+'\0'+size+'\0'+crc;
        byte[] hash=MessageDigest.getInstance("SHA-256").digest(identity.getBytes(StandardCharsets.UTF_8));
        StringBuilder key=new StringBuilder("owner-");
        for (byte b:hash)key.append(Character.forDigit((b>>>4)&15,16)).append(Character.forDigit(b&15,16));
        if(keys.add(key.toString()))videos.add(new Entry(source,path,name.isEmpty()?"Recording":name,extension,size,crc,key.toString()));
    }

    private static String clean(String s){
        return Normalizer.normalize(s.trim().replaceAll("\\s+"," "),Normalizer.Form.NFC);
    }
    private static String column(String s){ return clean(s.replace("\ufeff","")).toLowerCase(Locale.ROOT); }
    private static String value(List<String> fields,int index){
        return index>=0 && index<fields.size()?fields.get(index).trim():"";
    }
    private List<String> row(BufferedReader reader)throws IOException{
        List<String> fields=new ArrayList<>();
        StringBuilder part=new StringBuilder();
        boolean quoted=false; int count=0;
        for(;;){
            if((count&4095)==0)check();
            int c=reader.read();
            if(c<0){
                if(quoted)throw new IOException("An exported CSV ended inside a quoted field.");
                if(count==0)return null;
                fields.add(part.toString());return fields;
            }
            if(++count>262144 || --csvBudget<0 || fields.size()>1024)throw new IOException(BIG);
            if(c=='"'){
                if(!quoted && part.length()==0){quoted=true;continue;}
                if(quoted){
                    reader.mark(1);
                    if(reader.read()=='"')part.append('"');
                    else {reader.reset();quoted=false;}
                    continue;
                }
            }
            if(!quoted && (c==',' || c=='\n' || c=='\r')){
                fields.add(part.toString());part.setLength(0);
                if(c=='\r'){reader.mark(1);if(reader.read()!='\n')reader.reset();}
                if(c!=',')return fields;
            } else part.append((char)c);
        }
    }

    private void metadata(String name,InputStream in)throws IOException{
        BufferedReader reader=new BufferedReader(new InputStreamReader(in,StandardCharsets.UTF_8));
        reader.mark(1);if(reader.read()!=0xfeff)reader.reset();
        List<String> header=row(reader);
        if(header==null)return;
        for(int i=0;i<header.size();i++)header.set(i,column(header.get(i)));
        int id=header.indexOf("video id");
        int title=header.indexOf("video title (original)");
        if(title<0)title=header.indexOf("video title");
        if(title<0)title=header.indexOf("title");
        if(id<0)return;
        boolean playlist=header.contains("playlist video creation timestamp") || header.contains("playlist add date") ||
                header.contains("time added") || header.contains("playlist video creation time") ||
                name.toLowerCase(Locale.ROOT).endsWith("-videos.csv");
        if(!playlist && title<0)return;
        LinkedHashSet<String> list=null;
        if(playlist){
            if(memberships.size()>=4000 || name.length()>2048)throw new IOException(BIG);
            String base=clean(name.replaceFirst("(?i)(?:-videos)?\\.csv$",""));
            if(base.isEmpty())base="Playlist";
            String label=base;
            for(int n=2;memberships.containsKey(label);n++)label=base+" ("+n+")";
            list=new LinkedHashSet<>();memberships.put(label,list);
        }
        for(List<String> data;(data=row(reader))!=null;){
            if(++rows>MAX_ROWS)throw new IOException(BIG);
            String code=value(data,id);
            if(!VIDEO_ID.matcher(code).matches())continue;
            if(list!=null)list.add(code);
            else {
                String original=clean(value(data,title));
                if(original.length()>2048 || original.isEmpty())continue;
                String prev=titles.get(code);
                titles.put(code,prev!=null && !prev.equals(original)?"":original);
            }
        }
    }

    private Index finish()throws IOException{
        if(videos.isEmpty())throw new IOException("No videos found. Include Videos in your YouTube export and select every ZIP part or choose the saved recordings.");
        Set<String> known=new HashSet<>(titles.keySet());
        for(Set<String> ids:memberships.values())known.addAll(ids);
        Map<String,String> byTitle=new HashMap<>();
        for(Map.Entry<String,String> pair:titles.entrySet()){
            String title=pair.getValue();
            if(!title.isEmpty())byTitle.put(title,byTitle.containsKey(title)?"":pair.getKey());
        }
        List<Entry> all=new ArrayList<>();
        Map<String,Entry> byId=new HashMap<>();
        Set<String> collisions=new HashSet<>();
        for(Entry item:videos) {
            check();
            String id=known.contains(item.title)?item.title:null;
            Matcher suffix=TAGGED.matcher(item.title);
            if(id==null && suffix.find() && known.contains(suffix.group(1)))id=suffix.group(1);
            if(id==null)id=byTitle.get(item.title);
            if(id!=null && !id.isEmpty()){
                String original=titles.get(id);
                if(original!=null && !original.isEmpty())item=item.withTitle(original);
                if(byId.put(id,item)!=null)collisions.add(id);
            }
            all.add(item);
        }
        Map<String,List<Entry>> playlists=new LinkedHashMap<>();
        int missing=0;
        for(Map.Entry<String,LinkedHashSet<String>> list:memberships.entrySet()){
            check();
            List<Entry> entries=new ArrayList<>();
            for(String id:list.getValue()){
                Entry found=byId.get(id);
                if(found!=null && !collisions.contains(id))entries.add(found);
                else missing++;
            }
            playlists.put(list.getKey(),Collections.unmodifiableList(entries));
        }
        String note=missing>0?missing+" playlist "+(missing==1?"entry could":"entries could")+" not be matched. Include all ZIP parts and video metadata.":"";
        return new Index(all,playlists,note);
    }
}

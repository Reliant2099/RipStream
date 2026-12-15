package app.cutroom.phone;
import android.content.*;
import android.net.Uri;
import android.provider.OpenableColumns;
import android.os.ParcelFileDescriptor;
import android.database.*;
import java.nio.file.*;
import java.io.*;
import java.util.*;
import java.util.zip.*;
import java.nio.charset.StandardCharsets;
import org.robolectric.*;
import org.robolectric.shadows.ShadowContentResolver;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35,manifest=Config.NONE)
public class OwnerTest {
    static final String ROOT="Takeout/YouTube and YouTube Music/";
    static final byte[] DATA=new byte[1024*1024+65536];
    static final byte[] MIDI=new byte[550000];
    static final String META="\ufeff\"Video ID\",Video Description (Original),\"Video Title (Original)\",Privacy\r\n"
        +"clip0000001,\"two\r\nlines\",\"Family, \"\"Hello\"\"\",Private\r\n"
        +"clip0000002,,Second,Unlisted\r\n"
        +"clip0000003,,Similar,Unlisted\r\n"
        +"clip0000004,,Similar,Private\r\n";
    static final String LIST="Video ID,Playlist Video Creation Timestamp\nclip0000002,now\nclip0000001,then\nclip0000003,bad\nclip0000002,repeat\nclip0000009,missing\n";
    static final String CSV=ROOT+"video metadata/videos(1).csv";
    static final String PLAY=ROOT+"playlists/Trip-videos.csv";
    static final String VIDEOS=ROOT+"videos/";
    static final Map<String,byte[]> media=new LinkedHashMap<>();
    static {
        new Random(4).nextBytes(DATA);new Random(5).nextBytes(MIDI);
        media.put(VIDEOS+"Family, \"Hello\".mp4",DATA);
        media.put(VIDEOS+"clip0000002.webm",MIDI);
        media.put(VIDEOS+"Similar.mov",MIDI);
        media.put(VIDEOS+"Final [clip0000008].mp4",DATA);
        media.put("Takeout/Google Photos/videos/Other.mp4",DATA);
        media.put(ROOT+"music uploads/Another.mp4",MIDI);
    }
    Context app;
    Mock provider;
    static class Mock extends ContentProvider {
        File root;
        boolean forcePipe, unknownSize;
        public boolean onCreate(){return true;}
        public String getType(Uri uri){return "application/octet-stream";}
        public Uri insert(Uri u,ContentValues v){throw new UnsupportedOperationException();}
        public int delete(Uri uri,String selection,String[] args) {throw new UnsupportedOperationException();}
        public int update(Uri uri,ContentValues v,String selection,String[] args){throw new UnsupportedOperationException();}
        public MatrixCursor query(Uri u,String[] cols,String sql,String[] args,String order) {
            MatrixCursor c=new MatrixCursor(cols); File f=new File(root,u.getLastPathSegment());
            c.addRow(new Object[]{f.getName(),unknownSize?null:f.length()});return c;
        }
        public ParcelFileDescriptor openFile(Uri u,String mode)throws FileNotFoundException{
            if(forcePipe){forcePipe=false;throw new FileNotFoundException("nonseekable");}
            return ParcelFileDescriptor.open(new File(root,u.getLastPathSegment()),ParcelFileDescriptor.MODE_READ_ONLY);
        }
    }
    @org.junit.Before public void setup(){
        app=RuntimeEnvironment.getApplication();
        provider=new Mock();
        android.content.pm.ProviderInfo info=new android.content.pm.ProviderInfo();
        info.authority="owner";info.exported=true;
        provider.attachInfo(app,info);
        provider.root=app.getCacheDir();
        ShadowContentResolver.registerProviderInternal("owner",provider);
    }
    Uri create(String name,byte[] data)throws Exception{
        Files.write(new File(provider.root,name).toPath(),data);return Uri.parse("content://owner/"+Uri.encode(name));
    }
    Uri archive(String name,Map<String,byte[]> entries)throws Exception{
        ByteArrayOutputStream bytes=new ByteArrayOutputStream();
        try(ZipOutputStream out=new ZipOutputStream(bytes)){
            int i=0;
            for(Map.Entry<String,byte[]> item:entries.entrySet()){
                ZipEntry member=new ZipEntry(item.getKey());
                if((i++&1)==1){
                    CRC32 crc=new CRC32();crc.update(item.getValue());
                    member.setMethod(0);member.setSize(item.getValue().length);member.setCrc(crc.getValue());
                }
                out.putNextEntry(member);out.write(item.getValue());out.closeEntry();
            }
        }
        return create(name,bytes.toByteArray());
    }
    @Test public void splitExport()throws Exception{
        Uri a=archive("owner1.zip",media);
        Uri b=archive("owner2.zip",Map.of(CSV,META.getBytes(StandardCharsets.UTF_8),PLAY,LIST.getBytes(StandardCharsets.UTF_8)));
        List<Uri> selected=Arrays.asList(b,a,a);
        OwnerArchive.Index index=OwnerArchive.scan(app,selected);
        assertEquals(4,index.all.size());
        assertEquals(1,index.playlists.size());
        assertTrue(index.note.startsWith("2 playlist"));
        var trip=index.playlists.get("Trip");
        assertEquals(2,trip.size());
        assertEquals("Second",trip.get(0).title);assertEquals(".webm",trip.get(0).extension);
        assertEquals("Family, \"Hello\"",trip.get(1).title);
        assertEquals(index.all.get(1).key,trip.get(0).key);
        List<String> got=new ArrayList<>();
        OwnerArchive.stream(app,trip,(e,in)->{assertArrayEquals(e==trip.get(0)?MIDI:DATA,in.readAllBytes());got.add(e.title);});
        assertEquals(List.of("Second","Family, \"Hello\""),got);
        provider.forcePipe=true;
        var retry=OwnerArchive.scan(app,Arrays.asList(a,b));
        assertEquals(retry.all.get(0).key,index.all.get(0).key);
        assertFalse(Arrays.stream(provider.root.list()).anyMatch(s->s.startsWith("cutroom-import-")));
        System.out.println("PASS multiple ZIPs, stored/deflated members, unrelated products excluded, CSV BOM, multiline, escaped quotes, ordering, duplicates, unmatched, stable keys, nonseekable source");
    }
    @Test public void looseAndBadFiles()throws Exception{
        Uri a=create("clip0000002.mp4",DATA);
        Uri b=create("My list.csv",LIST.getBytes(StandardCharsets.UTF_8));
        Uri c=create("videos.csv",META.getBytes(StandardCharsets.UTF_8));
        var index=OwnerArchive.scan(app,Arrays.asList(a,b,c));
        assertEquals(1,index.all.size());assertEquals("Second",index.all.get(0).title);
        assertEquals(1,index.playlists.get("My list").size());
        OwnerArchive.stream(app,index.all,(e,in)->assertArrayEquals(DATA,in.readAllBytes()));
        Uri bad=archive("x.zip",Map.of(VIDEOS+"../bad.mp4",MIDI));
        try{OwnerArchive.scan(app,List.of(bad));fail("Traversal");}catch(IOException expected){assertTrue(expected.getMessage().contains("Unsafe"));}
        try{OwnerArchive.scan(app,List.of(b));fail("No media");}catch(IOException expected){assertTrue(expected.getMessage().contains("No videos"));}
        Uri plain=archive("original.zip",Map.of(VIDEOS+"file.mp4",DATA));
        var central=OwnerArchive.scan(app,List.of(plain));
        archive("original.zip",Map.of(VIDEOS+"file.mp4",MIDI));
        try{OwnerArchive.stream(app,central.all,(e,in)->fail("Changed archive"));fail("Changed");}catch(IOException expected){assertTrue(expected.getMessage().contains("changed"));}
        Thread.currentThread().interrupt();
        try {OwnerArchive.stream(app,index.all,(e,in)->fail("Canceled"));fail("No cancellation");}catch(InterruptedIOException expected){}finally{Thread.interrupted();}
        System.out.println("PASS standalone CSV and video, traversal refused, no media, changed archive, cancellation");
    }
}

package app.cutroom.phone;

import android.content.*;
import android.content.pm.ProviderInfo;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore.MediaColumns;
import java.io.*;
import java.lang.reflect.Proxy;
import java.nio.file.Files;
import java.util.*;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.*;
import org.robolectric.annotation.Config;
import org.robolectric.shadows.ShadowContentResolver;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class RecoveryTest {
    static class Downloads extends UiTest.FakeDownloads {
        boolean pending, interruptBefore, interruptAfter, noCursor, queryFails;
        String owner = "app.cutroom.phone";

        @Override public Uri insert(Uri uri, ContentValues values) {
            pending = true;
            return super.insert(uri, values);
        }
        @Override public int update(Uri uri, ContentValues v, String where, String[] args) {
            if (interruptBefore) throw new IllegalStateException("Before publish");
            int count = super.update(uri, v, where, args);
            pending = false;
            if (interruptAfter) throw new IllegalStateException("After publish");
            return count;
        }
        @Override public int delete(Uri uri, String where, String[] args) {
            assertTrue(pending);
            assertEquals(MediaColumns.IS_PENDING + "=1", where);
            return super.delete(uri, where, args);
        }
        @Override public MatrixCursor query(Uri uri, String[] cols, String sql, String[] args, String order) {
            if (noCursor) return null;
            if (queryFails) throw new IllegalStateException("Provider unavailable");
            MatrixCursor c = new MatrixCursor(cols);
            c.addRow(new Object[]{disk.length(),12346L,name,pending?1:0,path,owner});
            return c;
        }
        @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
            if ("r".equals(mode)) return ParcelFileDescriptor.open(disk, ParcelFileDescriptor.MODE_READ_ONLY);
            return super.openFile(uri,mode);
        }
    }

    private final OwnerTest fixture = new OwnerTest();
    private final Downloads output = new Downloads();
    private final MediaEngine.Listener quiet = (text, progress)->{};
    private Context app;
    private Uri source;
    private MediaEngine.Plan plan;
    private File journal;

    @Before public void setup() throws Exception {
        fixture.setup();
        app = fixture.app;
        ProviderInfo info = new ProviderInfo();
        info.authority = "media"; info.exported = true;
        output.attachInfo(app, info);
        output.disk = new File(app.getCacheDir(),"result.mp4");
        ShadowContentResolver.registerProviderInternal("media",output);
        source = fixture.create("sample.mp4",OwnerTest.DATA);
        plan = new MediaEngine(app).previewFiles(List.of(source),quiet);
        journal = new File(app.getNoBackupFilesDir(), "pending-save-v1");
    }

    private MediaEngine.BatchResult run(Context context) throws Exception {
        MediaEngine engine = new MediaEngine(context);
        engine.recover();
        return engine.runSelected(plan,new boolean[]{true},0,quiet);
    }

    @Test public void detectsReplacementEvenWithSameUriAndLength() throws Exception {
        for (boolean unknown : new boolean[]{false,true}) {
            fixture.provider.unknownSize = unknown;
            fixture.create("sample.mp4",OwnerTest.DATA);
            plan = new MediaEngine(app).previewFiles(List.of(source),quiet);
            assertEquals(1,run(app).saved);
            assertEquals(1,run(app).skipped);
            byte[] changed = OwnerTest.DATA.clone();
            changed[changed.length/2]++;
            fixture.create("sample.mp4",changed);
            assertEquals(1,run(app).saved);
            assertArrayEquals(changed,Files.readAllBytes(output.disk.toPath()));
        }
        assertEquals(4,output.published);
    }

    @Test public void legacyLooseOriginalRequiresAnExactMatch() throws Exception {
        run(app);
        SharedPreferences prefs = app.getSharedPreferences("completed-v1",0);
        String saved = (String)prefs.getAll().values().iterator().next();
        assertTrue(prefs.edit().clear().putString("0:"+plan.ids.get(0),saved).commit());
        assertEquals(1,run(app).skipped);
        byte[] changed = OwnerTest.DATA.clone();
        changed[1]++;
        fixture.create("sample.mp4",changed);
        assertEquals(1,run(app).saved);
        assertEquals(2,output.published);
    }

    @Test public void selectsOnlyFailuresAndNeverMarksAnIncompleteBatchGreen() throws Exception {
        Uri bad = fixture.create("empty.mp4",new byte[4]);
        Uri excluded = fixture.create("other.mp4",OwnerTest.MIDI);
        MediaEngine engine = new MediaEngine(app);
        plan = engine.previewFiles(List.of(source,bad,excluded),quiet);
        DownloadService.choosePlan(plan);
        DownloadService.checked[2] = false;
        DownloadService service = Robolectric.buildService(DownloadService.class).create().get();
        for (boolean first : new boolean[]{true,false}) {
            DownloadService.Task job = new DownloadService.Task("",true,0);
            DownloadService.current = job;
            MediaEngine.BatchResult result = engine.runSelected(job.list,job.selected,0,quiet);
            service.finishBatch(job,result);
            assertTrue(DownloadService.error);
            assertEquals(0,DownloadService.percent);
            assertTrue(DownloadService.message.startsWith(first?"Batch incomplete":"All recordings failed"));
            assertArrayEquals(new boolean[]{false,true,false},DownloadService.checked);
            assertEquals(1,output.published);
        }
    }

    @Test public void recoversOnlyOwnedPendingFilesAndStaleScratch() throws Exception {
        output.interruptBefore = true;
        assertThrows(IllegalStateException.class,()->run(app));
        assertTrue(journal.exists());
        File scratch = new File(app.getCacheDir(),"cutroom-"+UUID.randomUUID());
        assertTrue(scratch.mkdir());
        Files.write(new File(scratch,"source.part").toPath(),new byte[5]);
        File other = new File(app.getCacheDir(),"cutroom-other");
        assertTrue(other.mkdir());
        new MediaEngine(app).recover();
        assertEquals(1,output.deletes);
        assertFalse(journal.exists());
        assertFalse(scratch.exists());
        assertTrue(other.exists());
        assertThrows(IllegalStateException.class,()->run(app));
        output.owner = "another.app";
        new MediaEngine(app).recover();
        assertEquals(1,output.deletes);
        assertFalse(journal.exists());
    }

    @Test public void recoversPublicationWithoutWritingADuplicate() throws Exception {
        output.interruptAfter = true;
        assertThrows(IllegalStateException.class,()->run(app));
        assertTrue(journal.exists());
        assertFalse(PendingSave.read(journal).key.contains(source.toString()));
        assertEquals(1,run(app).skipped);
        assertFalse(journal.exists());
        output.interruptAfter = false;
        output.noCursor = true;
        assertThrows(IOException.class,()->run(app));
        output.noCursor = false;
        output.queryFails = true;
        assertThrows(IOException.class,()->run(app));
        output.queryFails = false;
        assertEquals(1,run(app).skipped);
        assertEquals(1,output.inserts);
        assertEquals(1,output.published);
        assertEquals(0,output.deletes);
    }

    @Test public void neverClaimsAChangedOutputDuringRecovery() throws Exception {
        output.interruptAfter = true;
        assertThrows(IllegalStateException.class,()->run(app));
        Files.write(output.disk.toPath(),new byte[OwnerTest.DATA.length]);
        output.interruptAfter = false;
        assertEquals(1,run(app).saved);
        assertEquals(2,output.published);
        assertEquals(0,output.deletes);
    }

    @Test public void failedHistoryCommitLeavesRepairableRecord() throws Exception {
        Context broken = new ContextWrapper(app) {
            @Override public Context getApplicationContext() {return this;}
            @Override public SharedPreferences getSharedPreferences(String name, int mode) {
                SharedPreferences prefs = super.getSharedPreferences(name,mode);
                SharedPreferences.Editor editor = (SharedPreferences.Editor) Proxy.newProxyInstance(
                    getClassLoader(),new Class<?>[]{SharedPreferences.Editor.class},(proxy,method,args)->
                        method.getName().equals("commit")?false:proxy);
                return (SharedPreferences) Proxy.newProxyInstance(getClassLoader(),new Class<?>[]{SharedPreferences.class},
                    (proxy,method,args)->method.getName().equals("edit")?editor:method.invoke(prefs,args));
            }
        };
        IOException failure = assertThrows(IOException.class,()->run(broken));
        assertTrue(failure.getMessage().contains("repair batch history"));
        assertTrue(journal.exists());
        assertEquals(1,run(app).skipped);
        assertEquals(1,output.published);
        assertFalse(journal.exists());
    }
}

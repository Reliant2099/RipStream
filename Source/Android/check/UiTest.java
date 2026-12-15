package app.cutroom.phone;
import android.content.Intent;
import android.content.*;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.MediaStore.MediaColumns;
import java.io.File;
import java.nio.file.Files;
import org.robolectric.shadows.ShadowContentResolver;
import android.os.Looper;
import android.view.View;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.EditText;
import android.widget.TextView;
import android.app.AlertDialog;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import java.io.FileOutputStream;
import java.lang.reflect.Method;
import org.robolectric.shadows.ShadowAlertDialog;
import java.lang.reflect.Field;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.Robolectric;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.android.controller.ActivityController;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;
import static org.robolectric.Shadows.shadowOf;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35,qualifiers="w393dp-h852dp-420dpi")
public class UiTest {
    static final String NEWER="{\"schema\":1,\"android\":{\"version\":\"0.6\",\"build\":9,\"tag\":\"android-0.6\"}}";
    static ActivityController<MainActivity> launch(Intent intent,AppUpdates.Source source) {
        ActivityController<MainActivity> ctl=Robolectric.buildActivity(MainActivity.class,intent);
        ctl.get().updateSource=source;
        return ctl.setup();
    }
    static ActivityController<MainActivity> launch(Intent intent) {
        return launch(intent,()->"{\"schema\":1}");
    }
    static void finishUpdate(MainActivity activity) throws Exception {
        activity.updateWorker.join(5000);
        assertFalse(activity.updateWorker.isAlive());
        idle();
        assertTrue(activity.checkUpdates.isEnabled());
    }
    static ManualDialog showManual(MainActivity activity) throws Exception {
        finishUpdate(activity);
        activity.help.performClick();idle();
        AlertDialog about=ShadowAlertDialog.getLatestAlertDialog();
        assertEquals("User manual",about.getButton(AlertDialog.BUTTON_NEGATIVE).getText().toString());
        about.getButton(AlertDialog.BUTTON_NEGATIVE).performClick();idle();
        assertTrue(activity.manual.isShowing());
        return activity.manual;
    }
    static void press(ManualDialog manual,String label) {
        java.util.ArrayList<View> found=new java.util.ArrayList<>();
        manual.getWindow().getDecorView().findViewsWithText(found,label,View.FIND_VIEWS_WITH_TEXT);
        assertEquals(label,1,found.size());
        assertTrue(found.get(0).isShown());
        found.get(0).performClick();idle();
    }
    static WebResourceRequest request(String url,boolean main) {
        return new WebResourceRequest(){
            public Uri getUrl(){return Uri.parse(url);}
            public boolean isForMainFrame(){return main;}
            public boolean isRedirect(){return false;}
            public boolean hasGesture(){return true;}
            public String getMethod(){return "GET";}
            public java.util.Map<String,String> getRequestHeaders(){return java.util.Collections.emptyMap();}
        };
    }
    @Test @Config(qualifiers="w320dp-h640dp-xhdpi")
    public void offlineManualOpensAndroidAndKeepsDownloadsSeparate() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(share(WATCH))) {
            MainActivity a=ctl.get();
            ManualDialog guide=showManual(a);
            WebView view=guide.reader;
            assertNotNull(view);
            assertEquals(ManualDialog.PAGE+"#android",shadowOf(view).getLastLoadedUrl());
            for(String name:new String[]{"Links","Uploads","Help"}) {
                press(guide,name);
                assertEquals(ManualDialog.PAGE+"#"+name.toLowerCase(java.util.Locale.ROOT),shadowOf(view).getLastLoadedUrl());
            }
            android.os.Bundle state=new android.os.Bundle();
            ctl.pause().saveInstanceState(state).resume();
            assertEquals("help",state.getString("manual"));
            press(guide,"Close");
            assertFalse(guide.isShowing());
            assertTrue(shadowOf(view).wasDestroyCalled());
            assertEquals(WATCH,a.link.getText().toString());
            assertNull(DownloadService.current);
            assertNull(shadowOf(a).getNextStartedActivity());
            a.openManual(state.getString("manual"));
            assertEquals("help",a.manual.chapter());
            ctl.newIntent(share(LIST));idle();
            assertNull(a.manual);
            assertEquals(LIST,a.link.getText().toString());
        }
    }
    @Test public void manualAllowsOnlyPackagedChapters() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(new Intent())) {
            MainActivity a=ctl.get();
            WebView view=showManual(a).reader;
            WebSettings options=view.getSettings();
            assertTrue(options.getBlockNetworkLoads());
            assertFalse(options.getAllowFileAccess());
            assertFalse(options.getAllowContentAccess());
            assertFalse(options.getAllowFileAccessFromFileURLs());
            assertFalse(options.getAllowUniversalAccessFromFileURLs());
            assertFalse(options.getJavaScriptCanOpenWindowsAutomatically());
            WebViewClient client=shadowOf(view).getWebViewClient();
            String html;
            try(java.io.InputStream in=a.getAssets().open("manual/index.html")){
                html=new String(in.readAllBytes(),java.nio.charset.StandardCharsets.UTF_8);
            }
            assertTrue(html.contains("default-src 'none'"));
            java.util.regex.Matcher chapters=java.util.regex.Pattern.compile("<article id=\"([a-z]+)\"").matcher(html);
            java.util.Set<String> found=new java.util.HashSet<>();
            while(chapters.find()) {
                String id=chapters.group(1);
                assertTrue(found.add(id));
                WebResourceRequest chapter=request(ManualDialog.PAGE+"#"+id,true);
                assertFalse(id,client.shouldOverrideUrlLoading(view,chapter));
                assertNull(client.shouldInterceptRequest(view,chapter));
            }
            assertEquals(14,found.size());
            assertTrue(found.containsAll(java.util.List.of("android","links","uploads","help")));
            for(String url:new String[]{"https://example.org/", "http://example.org", "file:///data/local/tmp/index.html",
                    "file:///android_asset/manual/../other", "content://test/doc", "javascript:alert(1)",
                    "intent://test/", "data:text/html,test", ManualDialog.PAGE+"?page=other", ManualDialog.PAGE+"#unknown"}) {
                WebResourceRequest link=request(url,true);
                assertTrue(url,client.shouldOverrideUrlLoading(view,link));
                assertNotNull(url,client.shouldInterceptRequest(view,link));
            }
            assertTrue(client.shouldOverrideUrlLoading(view,request(ManualDialog.PAGE,false)));
            String png="data:image/png;base64,iVBORw0KGgo=";
            assertTrue(html.contains("data:image/png;base64,"));
            assertNull(client.shouldInterceptRequest(view,request(png,false)));
            assertNotNull(client.shouldInterceptRequest(view,request(png,true)));
            assertNotNull(client.shouldInterceptRequest(view,request("data:text/html;base64,QQ==",false)));
            assertNotNull(client.shouldInterceptRequest(view,request("https://example.org/icon.png",false)));
            assertNull(shadowOf(a).getNextStartedActivity());
        }
    }
    @Test public void manualPdfUsesOnlyTheChosenDocument() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(share(WATCH))) {
            MainActivity a=ctl.get();
            ManualDialog guide=showManual(a);
            assertNull(shadowOf(a).getNextStartedActivity());
            press(guide,"Save PDF");
            var choose=shadowOf(a).getNextStartedActivityForResult();
            assertEquals(Intent.ACTION_CREATE_DOCUMENT,choose.intent.getAction());
            assertEquals("application/pdf",choose.intent.getType());
            assertEquals(ManualDialog.PDF,choose.intent.getStringExtra(Intent.EXTRA_TITLE));
            assertEquals(ManualDialog.CREATE_PDF,choose.requestCode);
            Uri uri=Uri.parse("content://synthetic/manual");
            java.util.concurrent.CountDownLatch closed=new java.util.concurrent.CountDownLatch(1);
            java.io.ByteArrayOutputStream output=new java.io.ByteArrayOutputStream(){
                @Override public void close(){closed.countDown();}
            };
            shadowOf(a.getContentResolver()).registerOutputStream(uri,output);
            Intent target=new Intent().setData(uri);
            a.onActivityResult(choose.requestCode,MainActivity.RESULT_CANCELED,target);
            assertEquals(0,output.size());
            for(String bad:new String[]{"file:///example.pdf","https://example.org/file","content:/no-authority"})
                assertFalse(ManualDialog.copyPdf(a,Uri.parse(bad)));
            assertFalse(ManualDialog.copyPdf(a,null));
            a.onActivityResult(choose.requestCode,MainActivity.RESULT_OK,target);
            assertTrue(closed.await(5,java.util.concurrent.TimeUnit.SECONDS));
            idle();
            try(java.io.InputStream in=a.getAssets().open("manual/"+ManualDialog.PDF)){
                assertArrayEquals(in.readAllBytes(),output.toByteArray());
            }
            assertTrue(output.size()>10000);
            assertEquals("%PDF-",output.toString("ISO-8859-1").substring(0,5));
            assertEquals(WATCH,a.link.getText().toString());
            assertNull(DownloadService.current);
            assertTrue(guide.isShowing());
        }
    }
    @Test public void recognizesPublicReelsAndRejectsIndirectLinks() {
        String facebook="https://www.facebook.com/reel/123456";
        String instagram="https://www.instagram.com/reel/Example_1-A/";
        for(String link:new String[]{facebook,"https://m.facebook.com/reels/123456/?mibextid=test",
                "https://web.facebook.com/reel/123456#extra"})
            assertEquals(facebook,MediaEngine.normalize(link,false));
        for(String link:new String[]{instagram,"https://instagram.com/reel/Example_1-A/?igsh=test",
                "https://www.instagram.com/reels/Example_1-A/","m.instagram.com/example.user/reel/Example_1-A"})
            assertEquals(instagram,MediaEngine.normalize(link,false));
        for(String link:new String[]{"https://facebook.com/share/r/123456/", "https://fb.watch/Example/",
                "https://instagram.com/direct/t/123456/", "https://instagram.com/share/reel/Example/",
                "https://instagram.com/reels/", "https://vm.tiktok.com/Example/", "https://vt.tiktok.com/Example/",
                "https://www.tiktok.com/t/Example/"}) {
            String hint=MediaEngine.shareHint(link);
            assertNotNull(link,hint);
            assertFalse(hint.contains("123456") || hint.contains("Example"));
            assertEquals(hint,assertThrows(IllegalArgumentException.class,()->MediaEngine.normalize(link,false)).getMessage());
            assertThrows(IllegalArgumentException.class,()->MediaEngine.normalize(link,true));
        }
        for(String link:new String[]{"https://instagram.com/reels/audio/","https://instagram.com/reels/audio/123/",
                "https://facebook.com/reel/abc","https://www.facebook.com.invalid/share/r/Example/",
                "https://example.com/?url=https://instagram.com/direct/t/123", "https://someone@instagram.com/direct/t/123"}) {
            assertNull(MediaEngine.shareHint(link));
            assertThrows(IllegalArgumentException.class,()->MediaEngine.normalize(link,false));
        }
    }
    @Test @Config(qualifiers="w320dp-h640dp-xhdpi")
    public void helpsReplaceAppSharesAndPastedChatLinks() throws Exception {
        String fb="https://www.facebook.com/share/r/Example/?mibextid=test";
        String chat="https://www.instagram.com/direct/t/123456/";
        String reel="https://www.instagram.com/reel/Example_1-A/?igsh=test";
        try(ActivityController<MainActivity> ctl=launch(share("Watch this Reel\n"+fb))){
            MainActivity a=ctl.get();
            assertEquals(fb,a.link.getText().toString());
            assertTrue(a.subtitle.getText().toString().contains("Facebook share link"));
            assertTrue(a.subtitle.getText().toString().contains("address bar"));
            assertTrue(a.paste.isShown() && a.paste.isEnabled());
            assertFalse(a.action.isEnabled());
            render(a,"facebook-link.png");
            ClipboardManager clipboard=a.getSystemService(ClipboardManager.class);
            clipboard.setPrimaryClip(ClipData.newPlainText("link",chat));
            a.paste.performClick();
            assertEquals(chat,a.link.getText().toString());
            assertTrue(a.subtitle.getText().toString().contains("Instagram chat"));
            assertTrue(a.subtitle.getText().toString().contains("Copy link"));
            assertFalse(a.action.isEnabled());
            assertNull(DownloadService.current);
            render(a,"instagram-link.png");
            clipboard.setPrimaryClip(ClipData.newPlainText("link",reel));
            a.paste.performClick();
            assertEquals(reel,a.link.getText().toString());
            assertFalse(a.paste.isShown());
            assertTrue(a.action.isEnabled());
            assertFalse(a.subtitle.getText().toString().contains("chat"));
            ctl.newIntent(share(LIST));
            assertTrue(a.batch);
            ctl.newIntent(share("Look at this "+chat));
            assertFalse(a.batch);
            assertTrue(a.subtitle.getText().toString().contains("Instagram chat"));
            a.uploads.performClick();
            assertTrue(a.action.isEnabled());
            ctl.newIntent(share("Watch this https://m.facebook.com/reel/123456/?ref=app"));
            assertFalse(a.owned || a.batch);
            assertTrue(a.action.isEnabled());
            assertFalse(a.paste.isShown());
            assertNull(DownloadService.current);
            assertNull(shadowOf(a).getNextStartedActivity());
        }
    }
    @Test public void socialAppsCanShareTextForReview() {
        Intent empty=new Intent(Intent.ACTION_SEND).setType("text/plain");
        try(ActivityController<MainActivity> ctl=launch(empty)){
            MainActivity a=ctl.get();
            assertTrue(a.status.getText().toString().contains("Copy link"));
            assertTrue(a.paste.isShown());
            Intent clip=new Intent(Intent.ACTION_SEND).setType("text/plain");
            clip.setClipData(ClipData.newPlainText("video","https://vm.tiktok.com/Example/"));
            ctl.newIntent(clip);
            assertTrue(a.subtitle.getText().toString().contains("short TikTok link"));
            assertTrue(a.paste.isShown());
            for(String link:new String[]{"https://youtu.be/clip0000001?si=test","https://facebook.com/reel/123456/",
                    "https://instagram.com/reel/Example123/?igsh=test","https://www.tiktok.com/@example/video/123456",
                    "https://x.com/example/status/123456?s=20","https://vimeo.com/123456?share=copy"}) {
                ctl.newIntent(share("Watch this video\n"+link+"\nShared from the app"));
                assertEquals(link,a.link.getText().toString());
                assertTrue(a.valid(link,false));
                assertFalse(a.batch || a.paste.isShown());
                assertTrue(a.action.isEnabled());
                assertNull(DownloadService.current);
            }
            assertNull(shadowOf(a).getNextStartedActivity());
        }
    }
    @Test public void checkAndOpenUpdates() throws Exception {
        Thread main=Thread.currentThread();
        try(ActivityController<MainActivity> ctl=launch(new Intent(),()->{
            assertNotSame(main,Thread.currentThread());
            return NEWER;
        })){
            MainActivity a=ctl.get();finishUpdate(a);
            assertTrue(a.checkUpdates.isShown());
            assertTrue(a.update.isShown());
            assertNull(shadowOf(a).getNextStartedActivity());
            a.update.performClick();
            Intent link=shadowOf(a).getNextStartedActivity();
            assertEquals(Intent.ACTION_VIEW,link.getAction());
            assertEquals("https://reliant2099.github.io/RipStream-Site/#android",link.getDataString());
            a.updateSource=()->NEWER.replace(":9",":8").replace("0.6","9.9");
            a.checkUpdates.performClick();finishUpdate(a);
            assertFalse(a.update.isShown());
            a.updateSource=()->{throw new java.io.IOException();};
            a.checkUpdates.performClick();finishUpdate(a);
            assertNull(shadowOf(a).getNextStartedActivity());
            ShadowAlertDialog.getLatestAlertDialog().getButton(AlertDialog.BUTTON_POSITIVE).performClick();
            idle();
            assertEquals(AppUpdates.RELEASES,shadowOf(a).getNextStartedActivity().getDataString());
        }
    }
    @Test public void validatesUpdateFeed() throws Exception {
        assertNull(AppUpdates.parse("{\"schema\":1,\"android\":null}"));
        assertNull(AppUpdates.parse("{\"schema\":1}"));
        assertEquals(Integer.MAX_VALUE,AppUpdates.parse(NEWER.replace(":9",":2147483647")).build);
        for(String bad:new String[]{"\"5\"","5.0","1e3","-1","0","2147483648","true","null"})
            assertThrows(java.io.IOException.class,()->AppUpdates.parse(NEWER.replace(":9",":"+bad)));
        for(String bad:new String[]{"android-0..1","android-0.","android-1/a","windows-1","android-1?foo","android-A"})
            assertThrows(java.io.IOException.class,()->AppUpdates.parse(NEWER.replace("android-0.6",bad)));
        for(String bad:new String[]{"0","0.12345","0.5b","0.5.0.1.2","0.５"})
            assertThrows(java.io.IOException.class,()->AppUpdates.parse(NEWER.replace("\"0.6\"","\""+bad+"\"")));
        for(String bad:new String[]{NEWER.replace(":1",":2"),NEWER.replace(":1",":\"1\""),NEWER+"{}",NEWER.replace(":1",":1,\"schema\":1")})
            assertThrows(java.io.IOException.class,()->AppUpdates.parse(bad));
        assertThrows(java.io.IOException.class,()->AppUpdates.read(new java.io.ByteArrayInputStream(new byte[16385])));
    }
    @Test public void throttlesAutomaticChecks() throws Exception {
        SharedPreferences prefs=org.robolectric.RuntimeEnvironment.getApplication().getSharedPreferences("cache",0);
        int[] requests={0};
        AppUpdates.Source source=()->{requests[0]++;return NEWER;};
        long hour=3600000L;
        AppUpdates.check(prefs,source,false,0);
        assertEquals(9,AppUpdates.check(prefs,source,false,24*hour-1).build);
        assertEquals(1,requests[0]);
        AppUpdates.check(prefs,source,false,24*hour);
        assertEquals(2,requests[0]);
        assertThrows(java.io.IOException.class,()->AppUpdates.check(prefs,()->"{}",true,24*hour));
        assertThrows(java.io.IOException.class,()->AppUpdates.check(prefs,source,false,25*hour-1));
        assertEquals(2,requests[0]);
        AppUpdates.check(prefs,source,false,25*hour);
        assertEquals(3,requests[0]);
    }
    public static class FakeDownloads extends ContentProvider {
        File disk;
        int inserts,deletes,published;
        String name,type,path;
        public boolean onCreate(){return true;}
        public String getType(Uri u){return type;}
        public Uri insert(Uri u,ContentValues v){
            assertTrue(u.toString().matches("content://media/external/downloads"));
            assertEquals((Integer)1,v.getAsInteger(MediaColumns.IS_PENDING));
            name=v.getAsString(MediaColumns.DISPLAY_NAME);type=v.getAsString(MediaColumns.MIME_TYPE);
            path=v.getAsString(MediaColumns.RELATIVE_PATH);
            return ContentUris.withAppendedId(u,++inserts);
        }
        public int delete(Uri uri,String selection,String[] args) {deletes++;return 1;}
        public int update(Uri uri,ContentValues v,String selection,String[] args) {
            assertEquals((Integer)0,v.getAsInteger(MediaColumns.IS_PENDING));
            published++;return 1;
        }
        public MatrixCursor query(Uri u,String[] cols,String sql,String[] args,String order) {
            MatrixCursor c=new MatrixCursor(cols);
            c.addRow(new Object[]{disk.length(),12346L,name,0,path,"app.cutroom.phone"});return c;
        }
        public ParcelFileDescriptor openFile(Uri u,String mode) throws java.io.FileNotFoundException {
            return ParcelFileDescriptor.open(disk,ParcelFileDescriptor.MODE_CREATE|ParcelFileDescriptor.MODE_WRITE_ONLY|ParcelFileDescriptor.MODE_TRUNCATE);
        }
    }
    @Test @Config(qualifiers="w320dp-h640dp-xhdpi")
    public void readsPackagedNoticesOffline() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(new Intent())) {
            MainActivity activity=ctl.get();
            finishUpdate(activity);
            activity.help.performClick();idle();
            AlertDialog about=ShadowAlertDialog.getLatestAlertDialog();
            assertEquals("Notices",about.getButton(AlertDialog.BUTTON_NEUTRAL).getText().toString());
            about.getButton(AlertDialog.BUTTON_NEUTRAL).performClick();idle();
            AlertDialog list=ShadowAlertDialog.getLatestAlertDialog();
            android.widget.ListView items=list.getListView();
            assertEquals(15,items.getCount());
            assertEquals("Component overview",items.getItemAtPosition(0));
            assertEquals("GNU GPL 3.0",items.getItemAtPosition(1));
            StringBuilder shown=new StringBuilder();
            for(int i=0;i<items.getCount();i++)
                shown.append(ThirdPartyNotices.read(activity.getAssets(),i));
            String[] assets=activity.getAssets().list("ripstream-notices");
            assertEquals(22,assets.length);
            for(String file:assets) {
                try(java.io.InputStream in=activity.getAssets().open("ripstream-notices/"+file)) {
                    assertTrue(file,shown.indexOf(new String(in.readAllBytes(),java.nio.charset.StandardCharsets.UTF_8))>=0);
                }
            }
            items.performItemClick(items.getChildAt(1),1,1);idle();
            AlertDialog reader=ShadowAlertDialog.getLatestAlertDialog();
            TextView body=reader.findViewById(android.R.id.message);
            assertTrue(body.getText().toString().contains("GNU GENERAL PUBLIC LICENSE"));
            assertEquals(0,body.getUrls().length);
            assertTrue(reader.getButton(AlertDialog.BUTTON_POSITIVE).isShown());
            android.view.ViewParent parent=body.getParent();
            while(parent!=null && !(parent instanceof android.widget.ScrollView)) parent=parent.getParent();
            assertNotNull("Long notices need a scrolling container",parent);
            android.widget.ScrollView scroll=(android.widget.ScrollView)parent;
            scroll.scrollBy(0,100);idle();
            assertTrue("Long notices need room to scroll",scroll.getScrollY()>0);
            reader.getButton(AlertDialog.BUTTON_POSITIVE).performClick();idle();
            assertTrue(list.isShowing());
            list.getButton(AlertDialog.BUTTON_POSITIVE).performClick();idle();
            assertNull(shadowOf(activity).getNextStartedActivity());
        }
    }
    @Test public void ownerWorkflow() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(new Intent())){
            MainActivity a=ctl.get();idle();
            a.uploads.performClick();idle();
            assertTrue(a.owned); assertFalse(a.link.isShown());
            assertTrue(a.sites[0].isShown() && a.sites[1].isShown());
            assertTrue(a.action.getText().toString().contains("Choose ZIPs"));
            render(a,"owner.png");
            a.sites[0].performClick();
            Intent external=shadowOf(a).getNextStartedActivity();
            assertEquals(Intent.ACTION_VIEW,external.getAction());
            assertEquals("takeout.google.com",external.getData().getHost());
            assertNull(DownloadService.current);
            a.action.performClick();
            Intent picker=shadowOf(a).getNextStartedActivity();
            assertEquals(Intent.ACTION_OPEN_DOCUMENT,picker.getAction());
            assertTrue(picker.getBooleanExtra(Intent.EXTRA_ALLOW_MULTIPLE,false));
            OwnerTest fixture=new OwnerTest(); fixture.setup();
            Uri videos=fixture.archive("myvids.zip",OwnerTest.media);
            Uri meta=fixture.archive("mylist.zip",java.util.Map.of(OwnerTest.CSV,OwnerTest.META.getBytes("UTF-8"),OwnerTest.PLAY,OwnerTest.LIST.getBytes("UTF-8")));
            MediaEngine engine=new MediaEngine(a);
            MediaEngine.Plan report=engine.previewFiles(java.util.List.of(videos,meta),(msg,p)->{});
            DownloadService.choosePlan(report); a.render();idle();
            assertEquals(4,report.titles.size());
            assertTrue(a.collection.isShown());
            a.collection.performClick();idle();
            AlertDialog dlg=ShadowAlertDialog.getLatestAlertDialog();
            dlg.getListView().performItemClick(dlg.getListView().getChildAt(1),1,1);idle();
            assertEquals("Trip",DownloadService.plan.playlist);
            assertEquals(2,DownloadService.plan.titles.size());
            assertEquals("Second",DownloadService.plan.titles.get(0));
            assertTrue(a.action.getText().toString().contains("Save 2 videos"));
            render(a,"owner-list.png");
            FakeDownloads provider=new FakeDownloads();
            android.content.pm.ProviderInfo info=new android.content.pm.ProviderInfo();
            info.authority="media";info.exported=true;
            provider.attachInfo(a.getApplicationContext(),info);
            provider.disk=new File(a.getCacheDir(),"local-video.webm");
            ShadowContentResolver.registerProviderInternal("media",provider);
            DownloadService.checked[1]=false;
            DownloadService.Task job=new DownloadService.Task("",true,0);
            assertTrue(job.owner()&&!job.scanning());
            engine.runSelected(job.list,job.selected,0,(text,p)->{});
            assertEquals(1,provider.published);
            assertEquals("Second.webm",provider.name);
            assertArrayEquals(OwnerTest.MIDI,Files.readAllBytes(provider.disk.toPath()));
            new MediaEngine(a).runSelected(job.list,job.selected,0,(text,p)->{});
            assertEquals(1,provider.published);
            a.uploads.performClick();idle();assertTrue(a.link.isShown());assertNull(DownloadService.plan);
            System.out.println("PASS owner workflow, Google handoff, picker, two ZIPs, playlist selection, original bytes, no repeats");
        }
    }
    @Test public void testPhoneStorage() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(new Intent())){
            MainActivity a=ctl.get();
            FakeDownloads provider=new FakeDownloads();
            android.content.pm.ProviderInfo info = new android.content.pm.ProviderInfo();
            info.authority="media"; info.exported=true;
            provider.attachInfo(a.getApplicationContext(),info);
            provider.disk=new File(a.getCacheDir(),"download.mp3");
            ShadowContentResolver.registerProviderInternal("media",provider);
            MediaEngine engine=new MediaEngine(a);
            Method publish=MediaEngine.class.getDeclaredMethod("publish",File.class,String.class,String.class);
            publish.setAccessible(true);
            Method exists=MediaEngine.class.getDeclaredMethod("alreadySaved",String.class);
            exists.setAccessible(true);
            File input=new File(a.getCacheDir(),"source.mp3");
            byte[] media=new byte[333333];
            new java.util.Random(3).nextBytes(media);
            Files.write(input.toPath(),media);
            String key="3:clip0000001";
            publish.invoke(engine,input,"First recording",key);
            assertEquals("First recording.mp3",provider.name);
            assertEquals("audio/mpeg",provider.type);
            assertEquals("Download/RipStream/",provider.path);
            assertEquals(1,provider.published);
            assertArrayEquals(media,Files.readAllBytes(provider.disk.toPath()));
            assertEquals(true,exists.invoke(engine,key));
            provider.path="Download/Cutroom/";
            assertEquals(true,exists.invoke(engine,key));
            provider.path="Download/Other/";
            assertEquals(false,exists.invoke(engine,key));
            provider.path="Download/RipStream/";
            assertEquals(false,exists.invoke(engine,"0:clip0000001"));
            Files.write(provider.disk.toPath(),new byte[3]);
            assertEquals(false,exists.invoke(engine,key));
            engine.cancel();
            try {publish.invoke(engine,input,"Second recording","3:clip0000002");fail("should stop");}
            catch(java.lang.reflect.InvocationTargetException ex){assertTrue(ex.getCause() instanceof InterruptedException);}
            assertEquals(1,provider.published);assertEquals(1,provider.deletes);
            System.out.println("PASS mock Android Downloads, output bytes, format-specific resume, changed-file detection, cancellation");
        }
    }
    static final String LIST = "https://www.youtube.com/playlist?list=PLabcdef0123456789xyz";
    static final String WATCH = "https://www.youtube.com/watch?v=clip0000001";
    static Object field(MainActivity a, String name) throws Exception {
        Field f = MainActivity.class.getDeclaredField(name);
        f.setAccessible(true);
        return f.get(a);
    }
    static Intent share(String value) {
        return new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT,value);
    }
    static void idle() { shadowOf(Looper.getMainLooper()).idle(); }
    private void render(MainActivity a, String path) throws Exception {
        idle();
        View screen=a.getWindow().getDecorView();
        Bitmap b=Bitmap.createBitmap(screen.getWidth(),screen.getHeight(),Bitmap.Config.ARGB_8888);
        screen.draw(new Canvas(b));
        try (FileOutputStream out=new FileOutputStream(path)) { b.compress(Bitmap.CompressFormat.PNG,100,out); }
        for (TextView v : new TextView[]{a.action,a.sourceType[1],a.formats[1],a.formats[0],a.kinds[0],a.hint,a.subtitle,a.review}) {
            if (v.getVisibility()!=View.VISIBLE) continue;
            assertTrue(v.getWidth()>0 && v.getHeight()>0);
            int[] origin=new int[2];
            v.getLocationOnScreen(origin);
            System.out.println("  "+v.getText()+" ["+origin[0]+","+origin[1]+"] "+v.getWidth()+"x"+v.getHeight()+" lines="+v.getLineCount());
            assertTrue(origin[0]>=0 && origin[0]+v.getWidth()<=screen.getWidth()+1);
            for(int j=0;j<v.getLineCount();j++) assertEquals(0,v.getLayout().getEllipsisCount(j));
        }
    }
    private void checkShare(MainActivity a) throws Exception {
        idle();
        assertEquals(true,field(a,"batch"));
        assertEquals(LIST, ((EditText)field(a,"link")).getText().toString());
        assertEquals(View.GONE,((View)field(a,"paste")).getVisibility());
        assertNull(DownloadService.current);
    }
    private DownloadService.Task startSingle(MainActivity a) {
        a.getPreferences(0).edit().putBoolean("asked",true).apply();
        a.action.performClick();
        DownloadService.Task task=DownloadService.current;
        assertNotNull(task);
        assertFalse(task.batch);
        assertFalse(a.link.isEnabled());
        return task;
    }
    @Test public void singleSaveRestoresPasteAndKeepsTheResult() throws Exception {
        String reel="https://www.facebook.com/reel/123456789";
        try(ActivityController<MainActivity> ctl=launch(share(reel))){
            MainActivity a=ctl.get();
            DownloadService service=Robolectric.buildService(DownloadService.class).create().get();
            MediaEngine.BatchResult saved=new MediaEngine.BatchResult();
            saved.saved=1;
            for(int kind:new int[]{0,1}) {
                a.kinds[kind].performClick();
                DownloadService.Task task=startSingle(a);
                DownloadService.show("Saving…",100,false);
                assertEquals(reel,a.link.getText().toString());
                if(kind==1)ctl.pause();
                service.finishBatch(task,saved);
                if(kind==1)ctl.resume();
                idle();
                assertEquals("",a.link.getText().toString());
                assertTrue(a.paste.isShown() && a.paste.isEnabled());
                assertEquals(saved.summary(),a.status.getText().toString());
                assertEquals(100,DownloadService.percent);
                assertTrue(a.kinds[kind].isSelected());
                ctl.newIntent(share(reel));
                assertEquals(reel,a.link.getText().toString());
                assertNull(DownloadService.current);
            }
        }
    }
    @Test public void stopFailureAndReplacementKeepTheLink() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(share(WATCH))){
            MainActivity a=ctl.get();
            DownloadService service=Robolectric.buildService(DownloadService.class).create().get();
            MediaEngine.BatchResult saved=new MediaEngine.BatchResult();
            saved.saved=1;
            DownloadService.Task stopped=startSingle(a);
            DownloadService.stopping=true;
            service.finishBatch(stopped,saved);
            assertEquals(WATCH,a.link.getText().toString());
            MediaEngine.BatchResult failed=new MediaEngine.BatchResult();
            failed.fail("clip0000001","Unavailable");
            service.finishBatch(startSingle(a),failed);
            assertTrue(DownloadService.error);
            assertEquals(WATCH,a.link.getText().toString());
            DownloadService.Task retry=startSingle(a);
            ctl.pause();
            service.finishBatch(retry,saved);
            String next="https://www.instagram.com/reel/Example/";
            ctl.newIntent(share(next)).resume();
            assertEquals(next,a.link.getText().toString());
            assertNull(DownloadService.current);
            DownloadService.Task pending=startSingle(a);
            a.link.setText(WATCH);
            service.finishBatch(pending,saved);
            assertEquals(WATCH,a.link.getText().toString());
        }
    }
    @Test public void savedWhileActivityIsBeingRecreated() throws Exception {
        android.os.Bundle state=new android.os.Bundle();
        DownloadService.Task task;
        try(ActivityController<MainActivity> ctl=launch(share(WATCH))){
            task=startSingle(ctl.get());
            ctl.pause().saveInstanceState(state);
        }
        MediaEngine.BatchResult saved=new MediaEngine.BatchResult();
        saved.saved=1;
        Robolectric.buildService(DownloadService.class).create().get().finishBatch(task,saved);
        try(ActivityController<MainActivity> ctl=Robolectric.buildActivity(MainActivity.class,share(WATCH))){
            MainActivity a=ctl.get();
            a.updateSource=()->"{\"schema\":1}";
            ctl.create(state).start().resume().visible();
            assertEquals("",a.link.getText().toString());
            assertEquals(saved.summary(),a.status.getText().toString());
            assertEquals(100,DownloadService.percent);
        }
    }
    @Test public void startAndType() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(new Intent())){
            MainActivity a=ctl.get();
            idle();
            EditText link=(EditText)field(a,"link");
            TextView paste=(TextView)field(a,"paste");
            TextView[] mode=(TextView[])field(a,"sourceType");
            assertEquals(false,field(a,"batch"));
            assertTrue(link.isShown());
            assertTrue(link.getWidth()>0);
            assertTrue(paste.isShown());
            assertTrue(paste.getWidth()>0);
            assertEquals("RipStream",a.getApplicationInfo().loadLabel(a.getPackageManager()).toString());
            render(a,"startup.png");
            System.out.println("PASS initial layout. Window "+a.getWindow().getDecorView().getWidth()+"x"+a.getWindow().getDecorView().getHeight()+", link "+link.getWidth()+", paste "+paste.getWidth());
            link.setText(WATCH);
            idle();
            assertEquals(View.GONE,paste.getVisibility());
            link.getText().clear();
            idle();
            assertEquals(View.VISIBLE,paste.getVisibility());
            System.out.println("PASS Paste hides on input and returns on clear");
            mode[1].performClick();
            idle();
            assertEquals(true,field(a,"batch"));
            link.setText(LIST);
            assertEquals(View.GONE,paste.getVisibility());
            link.setText("");
            assertEquals(View.VISIBLE,paste.getVisibility());
            mode[0].performClick();
            idle();
            assertEquals(false,field(a,"batch"));
            assertNull(DownloadService.current);
            System.out.println("PASS channel and single toggles and Paste in batch mode");
            ctl.newIntent(share(LIST));
            checkShare(a);
            System.out.println("PASS warm playlist share in existing activity");
        }
    }
    @Test @Config(qualifiers="w320dp-h640dp-xhdpi")
    public void testChoicesAndProgress() throws Exception {
        testChoicesAndProgress(true);
    }
    @Test public void standardPhonePreview() throws Exception {
        testChoicesAndProgress(false);
    }
    private void testChoicesAndProgress(boolean small) throws Exception {
        try(ActivityController<MainActivity> ctl=launch(share(LIST))){
            MainActivity a=ctl.get();
            checkShare(a);
            Method parse=MediaEngine.class.getDeclaredMethod("parsePlan",String.class,String.class);
            parse.setAccessible(true);
            String raw="{\"id\":\"clip0000001\",\"title\":\"First\"}\n"+
                "{\"id\":\"clip0000002\",\"title\":\"Second\"}\n"+
                "{\"id\":\"clip0000003\",\"title\":\"Third\"}\n"+
                "{\"id\":\"clip0000004\",\"availability\":\"private\",\"title\":\"Hidden\"}";
            DownloadService.plan=(MediaEngine.Plan)parse.invoke(null, LIST,raw);
            assertEquals(3,DownloadService.plan.titles.size());
            DownloadService.checked=new boolean[]{true,true,true};
            DownloadService.show("Preview complete",0,false);
            a.kinds[1].performClick();
            a.formats[1].performClick();
            assertEquals(3,a.format);
            assertTrue(a.action.getText().toString().contains("3 audio tracks"));
            render(a,small?"small.png":"review.png");
            if (small) {
                android.widget.ScrollView scroller = (android.widget.ScrollView)a.form.getParent();
                scroller.scrollTo(0,a.form.getHeight());
                idle();
                int[] position=new int[2];
                a.action.getLocationOnScreen(position);
                assertTrue(position[1]>=0 && position[1]+a.action.getHeight()<=a.getWindow().getDecorView().getHeight());
                scroller.scrollTo(0,0); idle();
            }
            a.review.performClick();
            idle();
            AlertDialog d=ShadowAlertDialog.getLatestAlertDialog();
            assertTrue(d.isShowing());
            d.getButton(AlertDialog.BUTTON_NEUTRAL).performClick();
            d.getListView().performItemClick(d.getListView().getChildAt(1),1,1);
            d.getButton(AlertDialog.BUTTON_POSITIVE).performClick();
            idle();
            assertArrayEquals(new boolean[]{false,true,false},DownloadService.checked);
            assertTrue(a.action.getText().toString().contains("1 audio track"));
            DownloadService.current=new DownloadService.Task(LIST,true,a.format);
            DownloadService.show("Synthetic task",43,false);
            idle();
            assertFalse(a.link.isEnabled());
            assertTrue(a.progress.isShown());
            assertEquals(43,a.progress.getProgress());
            assertEquals("Stop download",a.action.getText().toString());
            MediaEngine.BatchResult saved=new MediaEngine.BatchResult();
            saved.saved=1;
            Robolectric.buildService(DownloadService.class).create().get().finishBatch(DownloadService.current,saved);
            assertEquals(LIST,a.link.getText().toString());
            assertArrayEquals(new boolean[]{false,true,false},DownloadService.checked);
            a.link.setText("");
            idle();
            assertNull(DownloadService.plan);
            System.out.println("PASS "+(small?"320dp width with scroll":"393dp width")+", audio format, synthetic preview filtering, title selection, mock progress and clearing");
        }
    }
    @Test public void incomingPlaylist() throws Exception {
        try(ActivityController<MainActivity> ctl=launch(share(LIST))){
            checkShare(ctl.get());
            System.out.println("PASS cold playlist share. No download started.");
        }
    }
}

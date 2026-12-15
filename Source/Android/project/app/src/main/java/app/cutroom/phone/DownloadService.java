package app.cutroom.phone;

import android.app.*;
import android.content.*;
import android.content.pm.ServiceInfo;
import android.os.*;
import java.io.IOException;
import java.util.Arrays;
import android.net.Uri;
import java.util.List;

/** One foreground job at a time. Only the app can start the service. */
public final class DownloadService extends Service {
    private static final String CHANNEL="cutroom.transfers";
    private static final int NOTIFICATION=11;
    private final Handler ui=new Handler(Looper.getMainLooper());
    private NotificationManager notifications;
    private MediaEngine engine;
    // A foreground timeout can stop the service before its worker has left the
    // copy loop. A new worker must wait before recovering that worker's files.
    private static final Object TRANSFER_LOCK=new Object();
    private long previousUpdate;
    static final class Task {
        final String id=java.util.UUID.randomUUID().toString();
        final String address;
        final boolean batch;
        final int format;
        final MediaEngine.Plan list;
        final boolean[] selected;
        final List<Uri> documents;
        Task(String address,boolean batch,int format) {
            this.address=address; this.batch=batch; this.format=format;
            documents=null;
            list=batch && plan!=null && address.equals(plan.url) ? plan : null;
            selected=list==null?null:checked.clone();
        }
        Task(List<Uri> sources,int format) {
            documents=new java.util.ArrayList<>(sources); batch=true; list=null;
            address=""; this.format=format; selected=null;
        }
        boolean owner(){return documents!=null || list!=null && list.archive!=null;}
        boolean scanning() {return batch && list==null;}
    }

    // State stays inside the app process. Neither shared links nor jobs go into notifications.
    static Task current;
    // A paused or recreated activity can recognize its completed save by ID alone.
    static String savedSingleId;
    static MediaEngine.Plan plan;
    static boolean[] checked;
    static String message="";
    static boolean error,stopping;
    static int percent;
    static Runnable listener;
    static void clearPlan() { plan=null; checked=null; }
    static void choosePlan(MediaEngine.Plan next) {
        plan=next;
        checked=new boolean[next.titles.size()];
        Arrays.fill(checked,true);
    }
    static void show(String text,int progress,boolean failed) {
        message=text; percent=progress; error=failed;
        if(listener!=null) listener.run();
    }

    static void enqueue(Context context,Task task) {
        if(current!=null)return;
        current=task;
        stopping=false;
        show(task.scanning()?"Reading the list…":"Starting download…",0,false);
        try {
            context.startForegroundService(new Intent(context,DownloadService.class));
        } catch(RuntimeException e) {
            current=null;
            show("Keep RipStream open and try again.",0,true);
        }
    }
    static void stop(Context context) {
        if(current!=null && !stopping) {
            context.startService(new Intent(context,DownloadService.class).setAction("stop"));
        }
    }

    @Override public IBinder onBind(Intent intent) { return null; }
    @Override public void onCreate() {
        super.onCreate();
        notifications=getSystemService(NotificationManager.class);
        notifications.createNotificationChannel(new NotificationChannel(CHANNEL,"Downloads",NotificationManager.IMPORTANCE_LOW));
    }

    private Notification notice(Task job) {
        PendingIntent view=PendingIntent.getActivity(this,0,
            new Intent(this,MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP),
            PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,DownloadService.class).setAction("stop"),
            PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        return new Notification.Builder(this,CHANNEL).setSmallIcon(R.drawable.notify_download)
            .setContentTitle(job.scanning()?"Looking up recordings":"Saving to Downloads • RipStream")
            .setContentText(stopping?"Stopping…":percent<1?"Open RipStream for details":percent+"% complete")
            .setContentIntent(view).setOngoing(true).setOnlyAlertOnce(true)
            .setProgress(100,percent,percent<1).setVisibility(Notification.VISIBILITY_PRIVATE)
            .addAction(new Notification.Action.Builder(android.graphics.drawable.Icon.createWithResource(this,android.R.drawable.ic_delete),
                "Stop",stop).build()).build();
    }
    @Override public int onStartCommand(Intent intent,int flags,int id) {
        if(current==null){stopSelf();return START_NOT_STICKY;}
        if(intent!=null && "stop".equals(intent.getAction())) {
            stopping=true;
            if(engine!=null) engine.cancel();
            show("Stopping… Completed files will stay in Downloads.",percent,false);
            return START_NOT_STICKY;
        }
        if(engine!=null) return START_NOT_STICKY;
        Task job=current;
        try {
            startForeground(NOTIFICATION,notice(job),ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
            engine=new MediaEngine(this);
            MediaEngine active=engine;
            if(stopping) active.cancel();
            new Thread(()->{
                synchronized(TRANSFER_LOCK) { perform(job,active); }
            },"RipStream media").start();
        } catch(RuntimeException e) {
            finish(job,null,"Cannot start the transfer. Reopen RipStream and try again.",true);
        }
        return START_NOT_STICKY;
    }
    private void perform(Task job,MediaEngine active) {
        MediaEngine.Listener events=(message,p)->{
            ui.post(()->{
                if(current!=job || stopping)return;
                show(message,p,false);
                long now=SystemClock.elapsedRealtime();
                if(now-previousUpdate>1200) {
                    previousUpdate=now;
                    try {notifications.notify(NOTIFICATION,notice(job));} catch(RuntimeException ignored){}
                }
            });
        };
        try {
            active.recover();
            if(job.scanning()) {
                MediaEngine.Plan result=job.documents!=null?active.previewFiles(job.documents,events):active.preview(job.address,events);
                ui.post(()->finish(job,result,"Review your selection before downloading.",false));
            } else {
                MediaEngine.BatchResult result=job.batch?active.runSelected(job.list,job.selected,job.format,events):
                        active.run(job.address,false,job.format,events);
                ui.post(()->finishBatch(job,result));
            }
        } catch(Exception | LinkageError failure) {
            String msg=job.owner()?"Couldn’t read the selected files. Save the original ZIPs on this phone and choose them again.":"The media tools could not finish this job. Check storage and public access.";
            if(failure instanceof IOException || failure instanceof IllegalArgumentException) {
                String reason=failure.getMessage();
                if(reason!=null && reason.length()<180 && !reason.contains("/") && !reason.contains("\n")) msg=reason;
            }
            final String details=msg;
            ui.post(()->finish(job,null,details,true));
        }
    }
    void finishBatch(Task job,MediaEngine.BatchResult result) {
        if(current!=job)return;
        boolean failed=!result.failed.isEmpty();
        if(!job.batch && !stopping && !failed && result.saved>0) savedSingleId=job.id;
        if(!stopping && failed && job.list!=null && plan==job.list) {
            for(int n=0;n<checked.length;n++)
                checked[n]=job.selected[n] && result.failed.contains(plan.ids.get(n));
        }
        finish(job,null,result.summary(),failed);
    }
    private void finish(Task job,MediaEngine.Plan preview,String summary,boolean failed) {
        if(current!=job)return;
        if(stopping) {summary=job.scanning()?"Preview canceled.":"Stopped. Completed downloads are still on the phone.";failed=false;}
        else if(preview!=null) {
            choosePlan(preview);
        }
        boolean done=!stopping && !failed && !job.scanning();
        current=null; stopping=false; engine=null;
        stopForeground(STOP_FOREGROUND_REMOVE);
        stopSelf();
        show(summary,done?100:0,failed);
    }
    @Override public void onTimeout(int id,int type) {
        if(engine!=null) engine.cancel();
        current=null; stopping=false;
        show("Android paused this long transfer. Open RipStream to resume the batch.",0,true);
        stopForeground(STOP_FOREGROUND_REMOVE);
        stopSelf();
    }
    @Override public void onDestroy() {
        if(engine!=null) engine.cancel();
        super.onDestroy();
    }
}

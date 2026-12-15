package app.cutroom.phone;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.ClipboardManager;
import android.content.pm.PackageManager;
import android.content.res.ColorStateList;
import android.graphics.*;
import android.graphics.drawable.*;
import android.os.*;
import android.net.Uri;
import android.text.*;
import android.text.InputFilter;
import android.view.*;
import android.view.inputmethod.InputMethodManager;
import android.widget.*;
import java.util.Arrays;
import java.util.regex.*;
import static app.cutroom.phone.DownloadService.*;

public final class MainActivity extends Activity {
    static final int INK=0xff14171c, WELL=0xff1e232c, LINE=0xff363e4c, WHITE=0xfff4f6fa,
        MINT=0xff79f2c2, LILAC=0xffbba4ff, GRAY=0xffafb9c9, DARK=0xff0c2b23;
    LinearLayout form;
    EditText link;
    private String shareHint;
    private String pendingSingleId;
    private boolean syncingLink;
    TextView paste, action, subtitle, help, hint, review, status;
    TextView uploads, collection, importHint, another;
    TextView checkUpdates, update;
    AppUpdates.Source updateSource=AppUpdates::fetch;
    Thread updateWorker;
    TextView[] sites;
    LinearLayout importBox;
    View addressRow, sourceRow;
    boolean owned;
    static final int PICK_EXPORT=42;
    ManualDialog manual;
    TextView[] sourceType, kinds, formats;
    ProgressBar progress;
    boolean batch;
    int format;
    int videoOption=0, audioOption=0;
    private final Runnable refresh=this::render;

    int dp(int n){ return Math.round(n*getResources().getDisplayMetrics().density); }
    GradientDrawable box(int fill,int outline,int radius) {
        GradientDrawable d=new GradientDrawable();
        d.setColor(fill); d.setCornerRadius(dp(radius));
        if(outline!=0)d.setStroke(dp(1),outline);
        return d;
    }
    void surface(View v,int bg,int border,int radius) {
        v.setBackground(new RippleDrawable(ColorStateList.valueOf(0x36ffffff),box(bg,border,radius),null));
    }
    TextView label(String value,int sp,int color,boolean strong) {
        TextView t=new TextView(this);t.setText(value);t.setTextSize(sp);t.setTextColor(color);
        if(strong)t.setTypeface(Typeface.create("sans-serif-medium",Typeface.NORMAL));
        t.setIncludeFontPadding(false);t.setLineSpacing(dp(2),1);return t;
    }
    TextView button(String value,int sp) {
        TextView t=new Button(this,null,android.R.attr.borderlessButtonStyle);
        t.setText(value);t.setTextSize(sp);t.setAllCaps(false);t.setLetterSpacing(0);
        t.setGravity(Gravity.CENTER);t.setTypeface(Typeface.create("sans-serif-medium",Typeface.NORMAL));
        t.setTextColor(WHITE);t.setMinWidth(0);t.setMinimumWidth(0);t.setPadding(dp(7),dp(5),dp(7),dp(5));
        t.setMinHeight(dp(44));t.setMaxLines(2);t.setStateListAnimator(null);
        surface(t,WELL,0,10);return t;
    }
    void row(View v,int top,int height) {
        LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(-1,height<0?-2:dp(height));
        p.topMargin=dp(top);form.addView(v,p);
    }
    LinearLayout line() {
        LinearLayout l=new LinearLayout(this);l.setOrientation(LinearLayout.HORIZONTAL);
        l.setGravity(Gravity.CENTER_VERTICAL);return l;
    }
    TextView[] pair(String a,String b) {
        LinearLayout l=line();l.setBackground(box(WELL,LINE,14));l.setPadding(dp(5),dp(5),dp(5),dp(5));
        TextView[] options={button(a,14),button(b,14)};
        for(TextView option:options)l.addView(option,new LinearLayout.LayoutParams(0,-2,1));
        row(l,9,-1);return options;
    }
    void select(TextView[] options,int pick,int accent) {
        for(int i=0;i<2;i++) {
            TextView t=options[i];
            surface(t,i==pick?(accent==MINT?0xff223e37:0xff363148):0,i==pick?accent:0,10);
            t.setTextColor(i==pick?accent:GRAY);t.setSelected(i==pick);
            t.setEnabled(current==null);
        }
    }
    View wave() {
        return new View(this) {
            final Paint pen=new Paint(Paint.ANTI_ALIAS_FLAG);
            protected void onDraw(Canvas c) {
                float h=getHeight()/2f,w=getWidth();
                pen.setShader(new LinearGradient(0,0,w,0,new int[]{0x2379f2c2,MINT,0xff7dd1f7,LILAC,0x55bba4ff},null,Shader.TileMode.CLAMP));
                pen.setStrokeWidth(dp(2)); pen.setStrokeCap(Paint.Cap.ROUND);
                for(int i=0;i<48;i++) {
                    double t=i/47.0;
                    double a=.08+.68*Math.exp(-180*Math.pow(t-.29,2))+.95*Math.exp(-110*Math.pow(t-.58,2))+.55*Math.exp(-170*Math.pow(t-.85,2));
                    float y=(float)(h*a*(.37+.52*Math.pow(Math.cos(i*7.4),2)));
                    float x=w*(i+.5f)/48;c.drawLine(x,h-y,x,h+y,pen);
                }
            }
        };
    }
    @Override protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        ScrollView screen=new ScrollView(this);
        screen.setBackgroundColor(INK);screen.setFillViewport(true);screen.setClipToPadding(false);
        if(Build.VERSION.SDK_INT>=30) {
            getWindow().setDecorFitsSystemWindows(false);
            screen.setOnApplyWindowInsetsListener((v,insets)->{
                Insets bounds=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout()|WindowInsets.Type.ime());
                v.setPadding(bounds.left,bounds.top,bounds.right,bounds.bottom);return insets;
            });
        }
        form=new LinearLayout(this); form.setOrientation(LinearLayout.VERTICAL);
        form.setPadding(dp(20),dp(22),dp(20),dp(22));screen.addView(form,new ScrollView.LayoutParams(-1,-2));
        LinearLayout header=line();
        ImageView logo=new ImageView(this);logo.setImageResource(R.drawable.cutroom);
        header.addView(logo,dp(46),dp(46));
        TextView word=label("RipStream",29,WHITE,true);word.setTypeface(Typeface.DEFAULT_BOLD);
        word.setPadding(dp(10),0,dp(18),0);word.setLetterSpacing(-.035f);
        header.addView(word);header.addView(wave(),new LinearLayout.LayoutParams(0,dp(48),1)); row(header,0,-1);

        LinearLayout from=line();
        from.addView(label("Source",15,WHITE,true),new LinearLayout.LayoutParams(0,-2,1));
        uploads=button("Sign in  ·  My uploads",14);
        surface(uploads,0,0,10);uploads.setTextColor(MINT);
        uploads.setOnClickListener(v->showOwner(!owned));
        from.addView(uploads);row(from,9,-1);
        sourceType=pair("One video","Channel or playlist");
        sourceRow=(View)sourceType[0].getParent();
        sourceType[0].setOnClickListener(v->switchSource(false));sourceType[1].setOnClickListener(v->switchSource(true));
        LinearLayout field=line();field.setBackground(box(WELL,LINE,13));
        field.setPadding(dp(14),dp(4),dp(5),dp(4));
        link=new EditText(this);
        link.setTextSize(15);link.setTextColor(WHITE);link.setHintTextColor(GRAY);
        link.setInputType(InputType.TYPE_CLASS_TEXT|InputType.TYPE_TEXT_VARIATION_URI|InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        link.setSingleLine(true);link.setMinHeight(dp(46));link.setBackground(null);link.setPadding(0,0,dp(6),0);
        link.setFilters(new InputFilter[]{new InputFilter.LengthFilter(8192)});
        link.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        field.addView(link,new LinearLayout.LayoutParams(0,-2,1));
        paste=button("Paste",14);surface(paste,0xff373e4b,0,9);
        field.addView(paste,dp(72),-2);row(field,12,-1);addressRow=field;
        paste.setOnClickListener(v->{
            ClipboardManager cb=getSystemService(ClipboardManager.class);
            ClipData clip=cb.getPrimaryClip();
            CharSequence content=clip==null||clip.getItemCount()==0?null:clip.getItemAt(0).getText();
            if(TextUtils.isEmpty(content)) show("Copy a video or playlist link first.",0,true);
            else applyText(content.toString());
        });
        link.addTextChangedListener(new TextWatcher() {
            public void beforeTextChanged(CharSequence s,int a,int b,int c){}
            public void onTextChanged(CharSequence s,int a,int b,int c){}
            public void afterTextChanged(Editable s) {
                shareHint=MediaEngine.shareHint(s.toString());
                paste.setVisibility(s.length()==0 || shareHint!=null?View.VISIBLE:View.GONE);
                if(current==null && plan!=null && !plan.url.equals(s.toString())) clearPlan();
                if(syncingLink)return;
                pendingSingleId=null;
                if(current==null && action!=null) show("",0,false);
            }
        });
        subtitle=label("",13,GRAY,false);row(subtitle,8,-1);
        subtitle.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        buildOwnerPanel();
        review=button("",15);review.setTextColor(MINT);surface(review,0xff203932,0xff386a5c,11);
        review.setOnClickListener(v->choose());row(review,9,-1);

        row(label("Save as",15,WHITE,true),21,-1);
        kinds=pair("Video","Audio");
        kinds[0].setOnClickListener(v->change(videoOption)); kinds[1].setOnClickListener(v->change(2+audioOption));
        row(label("Format",15,WHITE,true),18,-1);
        formats=pair("Best available","MP4 for editing");
        formats[0].setOnClickListener(v->change(format>=2?2:0));
        formats[1].setOnClickListener(v->change(format>=2?3:1));
        hint=label("",13,GRAY,false);row(hint,9,-1);
        LinearLayout dest=line();
        TextView path=label("Downloads  /  RipStream",15,WHITE,true);
        dest.addView(path,new LinearLayout.LayoutParams(0,-2,1));
        TextView open=button("Open downloads ↗",13);open.setTextColor(MINT);surface(open,0,0,8);
        open.setOnClickListener(v->openDownloads());dest.addView(open);row(dest,13,-1);
        progress=new ProgressBar(this,null,android.R.attr.progressBarStyleHorizontal);
        progress.setProgressTintList(ColorStateList.valueOf(MINT));progress.setMax(100);row(progress,5,8);
        action=button("",16); action.setOnClickListener(v->startJob());row(action,10,56);
        status=label("",14,GRAY,false);status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);row(status,12,-1);
        help=button("About RipStream",13);help.setTextColor(GRAY);surface(help,0,0,8);
        LinearLayout footer=line();
        help.setOnClickListener(v->about());
        footer.addView(help,new LinearLayout.LayoutParams(0,-2,1));
        checkUpdates=button("Check for updates",13);checkUpdates.setTextColor(MINT);surface(checkUpdates,0,0,8);
        checkUpdates.setOnClickListener(v->checkForUpdates(true));
        footer.addView(checkUpdates,new LinearLayout.LayoutParams(0,-2,1));
        update=button("",14);update.setTextColor(MINT);surface(update,0xff203932,0xff386a5c,11);
        update.setVisibility(View.GONE);row(update,7,-1);row(footer,7,-1);
        setContentView(screen);
        if(current!=null) {
            batch=current.batch; owned=current.owner(); format=current.format;
            if(!owned)syncLink(current.address);
            if(!batch)pendingSingleId=current.id;
        } else if(saved!=null) {
            batch=saved.getBoolean("batch");format=saved.getInt("format");
            owned=saved.getBoolean("owned");
            if(!owned)syncLink(saved.getString("link",""));
            pendingSingleId=saved.getString("pendingSingleId");
        } else if(Intent.ACTION_SEND.equals(getIntent().getAction())) receive(getIntent());
        else if(plan!=null) {batch=true;owned=plan.archive!=null;if(!owned)syncLink(plan.url);}
        if(format>=2) audioOption=format-2; else videoOption=format;
        render();
        checkForUpdates(false);
        if(saved!=null && saved.containsKey("manual"))openManual(saved.getString("manual"));
    }

    void checkForUpdates(boolean manual) {
        checkUpdates.setEnabled(false);
        checkUpdates.setText("Checking…");
        updateWorker=new Thread(()->{
            try {
                long installed=getPackageManager().getPackageInfo(getPackageName(),0).getLongVersionCode();
                AppUpdates.Release latest=AppUpdates.check(getSharedPreferences("app_updates",MODE_PRIVATE),
                    updateSource,manual,System.currentTimeMillis());
                runOnUiThread(()->showUpdate(manual,latest,installed));
            } catch(Exception e){
                runOnUiThread(()->showUpdate(manual,null,-1));
            }
        },"RipStream update check");
        updateWorker.start();
    }
    void showUpdate(boolean manual,AppUpdates.Release latest,long installed) {
        if(isFinishing()||isDestroyed())return;
        checkUpdates.setEnabled(true);
        checkUpdates.setText("Check for updates");
        if(installed<0){
            if(manual)new AlertDialog.Builder(this).setTitle("Couldn’t check for updates")
                .setMessage("Try again later or view the Android download page.")
                .setPositiveButton("View downloads",(d,i)->openRelease(AppUpdates.RELEASES))
                .setNegativeButton("Close",null).show();
            return;
        }
        boolean newer=latest!=null && latest.build>installed;
        update.setVisibility(newer?View.VISIBLE:View.GONE);
        if(newer){
            update.setText("Update to "+latest.version+" ↗");
            update.setOnClickListener(v->openRelease(latest.page()));
        } else if(manual){
            Toast.makeText(this,latest==null?"No Android build published.":"RipStream is up to date.",Toast.LENGTH_LONG).show();
        }
    }
    void openRelease(String page) {
        try {startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse(page)));}
        catch(ActivityNotFoundException|SecurityException e) {
            Toast.makeText(this,"Open the RipStream download page in your browser.",Toast.LENGTH_LONG).show();
        }
    }
    @Override protected void onSaveInstanceState(Bundle out) {
        super.onSaveInstanceState(out);
        out.putString("link",link.getText().toString());out.putBoolean("batch",batch);out.putInt("format",format);
        out.putString("pendingSingleId",pendingSingleId);
        out.putBoolean("owned",owned);
        if(manual!=null && manual.isShowing())out.putString("manual",manual.chapter());
    }
    @Override protected void onDestroy() {
        if(manual!=null)manual.dismiss();
        super.onDestroy();
    }
    @Override protected void onResume(){super.onResume();listener=refresh;render();}
    @Override protected void onPause(){if(listener==refresh)listener=null;super.onPause();}
    @Override protected void onNewIntent(Intent i) {
        super.onNewIntent(i);
        if(Intent.ACTION_SEND.equals(i.getAction())) {
            if(current==null){
                if(manual!=null)manual.dismiss();
                setIntent(i);receive(i);
            }
            else Toast.makeText(this,"Finish the current job before sharing another link.",Toast.LENGTH_LONG).show();
        }
    }
    void receive(Intent i) {
        CharSequence text=i.getCharSequenceExtra(Intent.EXTRA_TEXT);
        ClipData clip=i.getClipData();
        if(TextUtils.isEmpty(text) && clip!=null && clip.getItemCount()>0)
            text=clip.getItemAt(0).getText();
        if(TextUtils.isEmpty(text)) {
            show("No link came through. On the video, choose Copy link and tap Paste here.",0,true);
            return;
        }
        applyText(text.toString());
    }
    // Restoring the field or clearing a saved link must not dismiss the transfer result.
    private void syncLink(String value) {
        syncingLink=true;
        link.setText(value);
        syncingLink=false;
    }
    void applyText(String raw) {
        if(owned)showOwner(false);
        Matcher url=Pattern.compile("(?i)https?://[^\\s<>\"\\u0000-\\u001F]+").matcher(raw);
        String value=url.find()?url.group().replaceFirst("[.,;)]+$",""):raw.trim();
        link.setText(value);
        link.setSelection(shareHint==null?link.length():0);
        if(shareHint!=null) {switchSource(false);return;}
        boolean single=valid(value,false), group=valid(value,true);
        if(single!=group) switchSource(group);
        else render();
    }
    boolean valid(String text,boolean group) {
        try {MediaEngine.normalize(text,group);return true;} catch(IllegalArgumentException ex){return false;}
    }
    void switchSource(boolean value) {
        if(batch!=value){batch=value;clearPlan();show("",0,false);}
        render();
    }
    void showOwner(boolean enable) {
        if(current!=null || owned==enable)return;
        getSystemService(InputMethodManager.class).hideSoftInputFromWindow(link.getWindowToken(),0);
        owned=enable;batch=enable;clearPlan();show("",0,false);render();
    }
    void buildOwnerPanel() {
        importBox=new LinearLayout(this);
        importBox.setOrientation(LinearLayout.VERTICAL);
        importBox.setPadding(dp(15),dp(14),dp(15),dp(12));
        importBox.setBackground(box(WELL,LINE,15));
        importBox.addView(label("Your YouTube uploads",18,WHITE,true));
        importHint=label("",14,GRAY,false);importHint.setPadding(0,dp(8),0,dp(12));
        importBox.addView(importHint);
        LinearLayout places=line();
        sites=new TextView[]{button("Google Takeout ↗",14),button("YouTube Studio ↗",14)};
        for(TextView t:sites){
            surface(t,0xff293e3c,0,9);t.setTextColor(MINT);
            LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-2,1);
            if(t==sites[1])p.leftMargin=dp(7);
            places.addView(t,p);
        }
        sites[0].setOnClickListener(v->openGoogle(false)); sites[1].setOnClickListener(v->openGoogle(true));
        importBox.addView(places);
        TextView details=label("Sign in on Google. RipStream can read only the files you choose.",12,GRAY,false);
        details.setPadding(0,dp(10),0,0);importBox.addView(details);
        row(importBox,4,-1);
        collection=button("All uploads",14);surface(collection,0xff302942,0xff605283,10);collection.setTextColor(LILAC);
        collection.setOnClickListener(v->pickCollection());row(collection,10,-1);
        another=button("Choose different files",14);another.setTextColor(GRAY);surface(another,0,0,8);
        another.setOnClickListener(v->pickFiles());row(another,2,-1);
    }
    void openGoogle(boolean studio) {
        try {
            Intent page=null;
            if(studio)page=getPackageManager().getLaunchIntentForPackage("com.google.android.apps.youtube.creator");
            if(page==null)page=new Intent(Intent.ACTION_VIEW,Uri.parse(studio?"https://studio.youtube.com/":"https://takeout.google.com/settings/takeout/custom/youtube"));
            startActivity(page);
        } catch(ActivityNotFoundException|SecurityException e) {
            show("Open Google Takeout or YouTube Studio in your phone’s browser.",0,true);
        }
    }
    void pickFiles() {
        Intent pick=new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
            .setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE,true);
        try {startActivityForResult(pick,PICK_EXPORT);}
        catch(ActivityNotFoundException e){show("A system file picker is required.",0,true);}
    }
    @Override protected void onActivityResult(int request,int result,Intent data) {
        super.onActivityResult(request,result,data);
        if(request==ManualDialog.CREATE_PDF) {
            if(result==RESULT_OK)ManualDialog.savePdf(getApplicationContext(),data==null?null:data.getData());
            return;
        }
        if(request!=PICK_EXPORT || result!=RESULT_OK || data==null || current!=null || !owned)return;
        java.util.LinkedHashSet<Uri> parts=new java.util.LinkedHashSet<>();
        ClipData clip=data.getClipData();
        if(clip!=null)for(int n=0;n<clip.getItemCount();n++)parts.add(clip.getItemAt(n).getUri());
        if(data.getData()!=null)parts.add(data.getData());
        parts.remove(null);
        if(parts.isEmpty() || parts.size()>500){show("Choose up to 500 files or ZIP parts at once.",0,true);return;}
        for(Uri uri:parts)if(!"content".equals(uri.getScheme())){show("Choose files through the Android file picker.",0,true);return;}
        clearPlan();
        enqueue(this,new Task(new java.util.ArrayList<>(parts),format));
    }
    void pickCollection() {
        if(current!=null || !owned || plan==null || plan.archive==null)return;
        OwnerArchive.Index index=plan.archive;
        java.util.List<String> keys=new java.util.ArrayList<>(index.playlists.keySet());
        String[] names=new String[keys.size()+1];
        names[0]="All uploads  ·  "+index.all.size();
        for(int i=0;i<keys.size();i++)names[i+1]=keys.get(i)+"  ·  "+index.playlists.get(keys.get(i)).size();
        new AlertDialog.Builder(this).setTitle("Choose a playlist").setItems(names,(d,n)->{
            if(current!=null || plan==null || plan.archive!=index)return;
            if(n>0 && index.playlists.get(keys.get(n-1)).isEmpty()) {
                show("No matching uploads found for that playlist. Include the video files and metadata from all ZIP parts.",0,true);return;
            }
            choosePlan(new MediaEngine.Plan(index,n==0?null:keys.get(n-1)));
            show("Review your selection before saving.",0,false);
        }).setNegativeButton("Cancel",null).show();
    }
    void change(int value) {
        format=value;
        if(format>=2)audioOption=format-2;else videoOption=format;
        show("",0,false);render();
    }
    void render() {
        boolean busy=current!=null;
        if(!busy && pendingSingleId!=null) {
            if(!batch && !owned && pendingSingleId.equals(savedSingleId))syncLink("");
            pendingSingleId=null;
        }
        boolean localReady=owned && plan!=null && plan.archive!=null;
        uploads.setText(owned?"Back to links":"Sign in  ·  My uploads");uploads.setEnabled(!busy);
        addressRow.setVisibility(owned?View.GONE:View.VISIBLE);
        sourceRow.setVisibility(owned?View.GONE:View.VISIBLE);
        subtitle.setVisibility(owned?View.GONE:View.VISIBLE);
        importBox.setVisibility(owned?View.VISIBLE:View.GONE);
        importHint.setText(localReady ? (plan.archive.note==null || plan.archive.note.isEmpty()?
            "Your files are ready. Choose a playlist or review individual titles.":plan.archive.note) :
            "For a channel or playlist, export Videos, Video metadata and Playlists as ZIP files in Takeout. Choose all parts from your phone or Drive.\n\nFor one video, open Studio, find it in Content and choose Save to device.");
        for(TextView t:sites)t.setEnabled(!busy);
        collection.setVisibility(localReady?View.VISIBLE:View.GONE);
        another.setVisibility(localReady?View.VISIBLE:View.GONE);
        another.setEnabled(!busy);collection.setEnabled(!busy && localReady && !plan.archive.playlists.isEmpty());
        if(localReady)collection.setText((plan.playlist==null?"All uploads":plan.playlist)+"  ·  "+plan.titles.size()
                +(plan.archive.playlists.isEmpty()?"":"     ▾"));
        link.setEnabled(!busy);paste.setEnabled(!busy);
        link.setHint(batch?"YouTube channel or playlist link":"Paste a public video link");
        boolean needsLink=!owned && !busy && shareHint!=null;
        subtitle.setText(needsLink?shareHint:batch?"Preview the list before saving. You can select individual titles.":"YouTube, Facebook, Instagram, TikTok, X and Vimeo");
        subtitle.setTextColor(needsLink?0xffffce88:GRAY);
        formats[1].setText(format>=2?"MP3 · 320 kbps":"MP4 for editing");
        formats[0].setText(owned&&format<2?"Original file":"Best available");
        select(sourceType,batch?1:0,MINT);select(kinds,format>=2?1:0,format>=2?LILAC:MINT);
        select(formats,format%2,format>=2?LILAC:MINT);
        hint.setText(new String[]{"Keeps the original streams in MP4 or MKV without re-encoding.",
                "Converts to H.264 video with AAC sound. Large files can take a while.",
                "Keeps the original audio without re-encoding, usually M4A or Opus.",
                "Converts audio to a stereo MP3 at 320 kbps."}[format]);
        if(owned&&format==0)hint.setText("Copies each original file without re-encoding.");
        boolean ready=batch&&plan!=null && (plan.archive!=null)==owned;
        int count=0;
        if(ready) {
            for(boolean b:checked)if(b)count++;
            review.setText("Review titles     ·     "+count+" of "+checked.length+" selected");
        }
        review.setVisibility(ready?View.VISIBLE:View.GONE);review.setEnabled(!busy);
        progress.setVisibility(busy?View.VISIBLE:View.GONE);progress.setIndeterminate(percent<=0);progress.setProgress(percent);
        action.setEnabled(!stopping && !needsLink);
        String output=format>=2?"audio track":"video";
        action.setText(busy?(stopping?"Stopping…":current.scanning()?"Cancel preview":"Stop download"):
            ready?(count==0?"Choose titles":(owned?"Save ":"Download ")+count+" "+output+(count==1?"":"s")):
            owned?"Choose ZIPs or videos":batch?"Preview recordings":"Download "+output);
        surface(action,busy || needsLink?0xff373e4b:MINT,0,13);action.setTextColor(needsLink?GRAY:busy?WHITE:DARK);
        status.setText(message.isEmpty()?(owned?"Choose your downloaded files. Private web links alone won’t work.":"Use recordings you own or have permission to download."):message);
        status.setTextColor(error?0xffffaa9c:percent==100?MINT:GRAY);
    }
    void choose() {
        if(plan==null||current!=null)return;
        MediaEngine.Plan list=plan;
        boolean[] next=checked.clone();
        AlertDialog dialog=new AlertDialog.Builder(this)
            .setTitle("Choose recordings")
            .setMultiChoiceItems(list.titles.toArray(new String[0]),next,(d,k,b)->next[k]=b)
            .setNegativeButton("Cancel",null).setPositiveButton("Apply",(d,k)->{
                if(plan==list){checked=next;render();}
            }).setNeutralButton("Select all",null).create();
        dialog.show();
        Button toggle=dialog.getButton(AlertDialog.BUTTON_NEUTRAL);
        Runnable title=()->{int n=0;for(boolean b:next)if(b)n++;dialog.setTitle(n+" of "+next.length+" selected");toggle.setText(n==next.length?"Clear all":"Select all");};
        title.run();
        dialog.getListView().setOnItemClickListener((parent,view,pos,id)->{next[pos]=dialog.getListView().isItemChecked(pos);title.run();});
        toggle.setOnClickListener(v->{
            boolean all=true;for(boolean b:next)if(!b){all=false;break;}
            Arrays.fill(next,!all);
            for(int i=0;i<next.length;i++)dialog.getListView().setItemChecked(i,!all);
            title.run();
        });
    }
    void startJob() {
        if(current!=null){stop(this);return;}
        if(owned && (plan==null || plan.archive==null)){pickFiles();return;}
        String address;
        try {address=owned?"":MediaEngine.normalize(link.getText().toString(),batch);}
        catch(IllegalArgumentException e){show(e.getMessage(),0,true);return;}
        getSystemService(InputMethodManager.class).hideSoftInputFromWindow(link.getWindowToken(),0);
        if(batch && plan!=null) {
            boolean any=false;for(boolean b:checked)if(b){any=true;break;}
            if(!any){choose();return;}
        }
        if(!owned&&!address.equals(link.getText().toString()))link.setText(address);
        if(Build.VERSION.SDK_INT>=33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS)!=PackageManager.PERMISSION_GRANTED &&
                !getPreferences(0).getBoolean("asked",false)) {
            getPreferences(0).edit().putBoolean("asked",true).apply();
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS},11);
        }
        Task job=new Task(address,batch,format);
        if(!batch)pendingSingleId=job.id;
        enqueue(this,job);
    }
    void openDownloads() {
        try { startActivity(new Intent(DownloadManager.ACTION_VIEW_DOWNLOADS)); }
        catch(ActivityNotFoundException e){Toast.makeText(this,"In Files, open Downloads → RipStream.",Toast.LENGTH_LONG).show();}
    }
    void openManual(String chapter) {
        if(manual!=null && manual.isShowing())return;
        manual=new ManualDialog(this,chapter);
        manual.setOnDismissListener(closed->{if(manual==closed)manual=null;});
        manual.show();
    }
    void about() {
        new AlertDialog.Builder(this).setTitle("RipStream for Android  ·  0.5.3")
            .setMessage("Paste a public or unlisted link, or use My uploads for private recordings you own. Google handles sign-in and sends your selected export to the phone. RipStream reads the files you choose.\n\nRun the same batch again in the same format to skip completed files. Keep free space for source and converted copies. Files in Downloads can be seen outside RipStream.\n\nDownloads contact the selected site and its media servers. RipStream uses yt-dlp, FFmpeg and youtubedl-android. The source package includes component notices.")
            .setNeutralButton("Notices",(dialog,which)->ThirdPartyNotices.show(this))
            .setNegativeButton("User manual",(dialog,which)->openManual("android"))
            .setPositiveButton("Done",null).show();
    }
}

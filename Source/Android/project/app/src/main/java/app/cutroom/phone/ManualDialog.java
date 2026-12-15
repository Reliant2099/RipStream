package app.cutroom.phone;

import android.app.Dialog;
import android.content.*;
import android.graphics.Insets;
import android.net.Uri;
import android.os.*;
import android.view.*;
import android.webkit.*;
import android.widget.*;
import java.io.*;
import static app.cutroom.phone.MainActivity.*;

/** Full-screen guide. Only the bundled document runs its chapter and search script. */
final class ManualDialog extends Dialog {
    static final int CREATE_PDF=43;
    static final String PAGE="file:///android_asset/manual/index.html";
    static final String PDF="RipStream-User-Manual.pdf";
    private final MainActivity host;
    private final LinearLayout layout;
    WebView reader;

    ManualDialog(MainActivity activity,String chapter) {
        super(activity,android.R.style.Theme_Material_NoActionBar);
        host=activity;
        setTitle("RipStream user manual");
        layout=new LinearLayout(host);
        layout.setOrientation(LinearLayout.VERTICAL);
        layout.setBackgroundColor(INK);
        getWindow().setSoftInputMode(WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE);
        if(Build.VERSION.SDK_INT>=30) {
            getWindow().setDecorFitsSystemWindows(false);
            layout.setOnApplyWindowInsetsListener((v,insets)->{
                Insets bounds=insets.getInsets(WindowInsets.Type.systemBars()|WindowInsets.Type.displayCutout()|WindowInsets.Type.ime());
                v.setPadding(bounds.left,bounds.top,bounds.right,bounds.bottom);
                return insets;
            });
        }
        LinearLayout bar=host.line();
        control(bar,"Close",v->dismiss());
        control(bar,"Links",v->open("links"));
        control(bar,"Uploads",v->open("uploads"));
        control(bar,"Help",v->open("help"));
        control(bar,"Save PDF",v->pickDestination()).setTextColor(MINT);
        layout.addView(bar,-1,-2);
        setContentView(layout);
        try {
            reader=new WebView(host);
            configure(reader);
            layout.addView(reader,new LinearLayout.LayoutParams(-1,0,1));
            open(chapter);
        } catch(RuntimeException | LinkageError unavailable) {
            fallback();
        }
    }

    private TextView control(LinearLayout bar,String label,View.OnClickListener click) {
        TextView button=host.button(label,13);
        button.setPadding(host.dp(2),host.dp(4),host.dp(2),host.dp(4));
        button.setMinHeight(host.dp(48));
        host.surface(button,0,0,8);
        button.setOnClickListener(click);
        bar.addView(button,new LinearLayout.LayoutParams(0,-2,1));
        return button;
    }

    static boolean local(String url) {
        return PAGE.equals(url) || (url!=null && url.startsWith(PAGE+"#") &&
                url.substring(PAGE.length()+1).matches(
                        "start|setup|first|links|formats|convert|batch|signin|browser|android|uploads|linux|controls|help|content"));
    }

    String chapter() {
        String url=reader==null?null:reader.getUrl();
        return local(url) && !PAGE.equals(url)?url.substring(PAGE.length()+1):"android";
    }

    private void open(String chapter) {
        if(reader==null)return;
        String url=PAGE+"#"+chapter;
        reader.loadUrl(local(url)?url:PAGE+"#android");
    }

    @android.annotation.SuppressLint("SetJavaScriptEnabled")
    private void configure(WebView view) {
        view.setBackgroundColor(INK);
        view.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO_EXCLUDE_DESCENDANTS);
        WebSettings settings=view.getSettings();
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        settings.setAllowFileAccessFromFileURLs(false);
        settings.setAllowUniversalAccessFromFileURLs(false);
        settings.setBlockNetworkLoads(true);
        settings.setJavaScriptCanOpenWindowsAutomatically(false);
        // The manual has an inline search and navigation script. No native bridge is exposed.
        settings.setJavaScriptEnabled(true);
        view.setDownloadListener((url,agent,disposition,type,size)->{});
        view.setWebViewClient(new WebViewClient(){
            @Override public boolean shouldOverrideUrlLoading(WebView web,WebResourceRequest request) {
                return !request.isForMainFrame() || !local(request.getUrl().toString());
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView web,WebResourceRequest request) {
                // Some WebViews also dispatch the self-contained PNG screenshots here.
                String url=request.getUrl().toString();
                if(request.isForMainFrame()?local(url):url.startsWith("data:image/png;base64,"))return null;
                return new WebResourceResponse("text/plain","UTF-8",new ByteArrayInputStream(new byte[0]));
            }
            @Override public void onPageFinished(WebView web,String url) {
                if(web!=reader || !local(url))return;
                // Present the static text of web links. Browser-only actions are unavailable here.
                web.evaluateJavascript("document.querySelectorAll('#print,.resource').forEach(e=>e.remove());"+
                    "document.querySelectorAll('a[href]:not([href^=\"#\"])').forEach(e=>e.removeAttribute('href'));",null);
            }
            @Override public void onReceivedError(WebView web,WebResourceRequest req,WebResourceError error) {
                if(web==reader && req.isForMainFrame())fallback();
            }
            @Override public boolean onRenderProcessGone(WebView web,RenderProcessGoneDetail detail) {
                if(web==reader)fallback();
                return true;
            }
        });
    }

    private void fallback() {
        release();
        LinearLayout bar=(LinearLayout)layout.getChildAt(0);
        for(int i=1;i<=3;i++)bar.getChildAt(i).setVisibility(View.GONE);
        TextView message=host.label("The built-in reader is unavailable. Tap Save PDF and open the saved copy.",16,WHITE,false);
        int padding=host.dp(20);
        message.setPadding(padding,padding,padding,padding);
        layout.addView(message);
    }

    private void release() {
        if(reader==null)return;
        layout.removeView(reader);
        reader.destroy();
        reader=null;
    }

    @Override protected void onStop() {
        release();
        super.onStop();
    }

    private void pickDestination() {
        Intent create=new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                .setType("application/pdf").putExtra(Intent.EXTRA_TITLE,PDF);
        try {host.startActivityForResult(create,CREATE_PDF);}
        catch(ActivityNotFoundException | SecurityException e) {
            Toast.makeText(host,"A system file picker is required to save the PDF.",Toast.LENGTH_LONG).show();
        }
    }

    static void savePdf(Context app,Uri target) {
        new Thread(()->{
            boolean saved=copyPdf(app,target);
            new Handler(Looper.getMainLooper()).post(()->Toast.makeText(app,
                    saved?"User manual saved.":"Couldn’t save the PDF. Choose another location.",
                    Toast.LENGTH_LONG).show());
        },"RipStream manual export").start();
    }

    static boolean copyPdf(Context app,Uri target) {
        if(target==null || !"content".equals(target.getScheme()) || target.getAuthority()==null)return false;
        try(InputStream in=app.getAssets().open("manual/"+PDF);
            OutputStream out=app.getContentResolver().openOutputStream(target,"wt")) {
            if(out==null)return false;
            byte[] buffer=new byte[32768];
            for(int n;(n=in.read(buffer))!=-1;)out.write(buffer,0,n);
            return true;
        } catch(IOException | RuntimeException unavailable) {
            return false;
        }
    }
}

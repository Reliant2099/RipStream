package app.cutroom.phone;

import android.content.SharedPreferences;
import android.util.JsonReader;
import android.util.JsonToken;
import java.io.*;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.util.HashSet;
import javax.net.ssl.HttpsURLConnection;

/** Public version metadata only. The feed cannot change the download page or trigger an installation. */
final class AppUpdates {
    static final String RELEASES="https://reliant2099.github.io/RipStream-Site/#android";
    private static final String FEED="https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json";
    private static final long HOUR=3600000L;
    private static final int LIMIT=16384;

    interface Source { String fetch() throws IOException; }

    static String fetch() throws IOException {
        HttpsURLConnection c=(HttpsURLConnection)new URL(FEED).openConnection();
        try {
            c.setInstanceFollowRedirects(false);
            c.setUseCaches(false);
            c.setConnectTimeout(4000);
            c.setReadTimeout(4000);
            if(c.getResponseCode()!=200 || c.getContentLengthLong()>LIMIT)throw new IOException();
            try(InputStream in=c.getInputStream()){return read(in);}
        } finally {c.disconnect();}
    }

    static String read(InputStream in) throws IOException {
        byte[] bytes=new byte[LIMIT+1];
        int n=0, count;
        while((count=in.read(bytes,n,bytes.length-n))!=-1){
            n+=count;
            if(n>LIMIT)throw new IOException();
        }
        return new String(bytes,0,n,StandardCharsets.UTF_8);
    }

    static final class Release {
        final int build;
        final String version, tag;
        private Release(int build,String version,String tag) throws IOException {
            if(build<1 || !version.matches("[0-9]{1,4}(\\.[0-9]{1,4}){1,3}") ||
               !tag.matches("android-[0-9][a-z0-9.-]{0,62}") || tag.contains("..") || tag.endsWith("."))
                throw new IOException();
            this.build=build;this.version=version;this.tag=tag;
        }
        String page(){return RELEASES;}
    }

    private static int number(JsonReader r) throws IOException {
        if(r.peek()!=JsonToken.NUMBER)throw new IOException();
        String value=r.nextString();
        if(!value.matches("[1-9][0-9]{0,9}"))throw new IOException();
        long n=Long.parseLong(value);
        if(n>Integer.MAX_VALUE)throw new IOException();
        return (int)n;
    }
    private static String string(JsonReader r) throws IOException {
        if(r.peek()!=JsonToken.STRING)throw new IOException();
        return r.nextString();
    }
    private static Release android(JsonReader r) throws IOException {
        if(r.peek()==JsonToken.NULL){r.nextNull();return null;}
        int build=0;
        String version="",tag="";
        HashSet<String> keys=new HashSet<>();
        r.beginObject();
        while(r.hasNext()){
            String key=r.nextName();
            if(!keys.add(key))throw new IOException();
            switch(key){
                case "build":build=number(r);break;
                case "version":version=string(r);break;
                case "tag":tag=string(r);break;
                default:r.skipValue();
            }
        }
        r.endObject();
        return new Release(build,version,tag);
    }
    static Release parse(String body) throws IOException {
        try(JsonReader r=new JsonReader(new StringReader(body))){
            int schema=0;
            Release release=null;
            HashSet<String> keys=new HashSet<>();
            r.beginObject();
            while(r.hasNext()){
                String key=r.nextName();
                if(!keys.add(key))throw new IOException();
                switch(key){
                    case "schema":schema=number(r);break;
                    case "android":release=android(r);break;
                    default:r.skipValue();
                }
            }
            r.endObject();
            if(schema!=1 || r.peek()!=JsonToken.END_DOCUMENT)throw new IOException();
            return release;
        } catch(IllegalStateException e){throw new IOException(e);}
    }

    // Serialize checks across activity recreation. Only the background worker calls this.
    static synchronized Release check(SharedPreferences prefs,Source source,boolean manual,long now) throws IOException {
        long elapsed=now-prefs.getLong("checked",0);
        if(!manual && elapsed>=0 && prefs.contains("checked")){
            if(prefs.getBoolean("failed",false)){
                if(elapsed<HOUR)throw new IOException();
            } else if(elapsed<24*HOUR){
                int build=prefs.getInt("build",0);
                if(build==0)return null;
                return new Release(build,prefs.getString("version",""),prefs.getString("tag",""));
            }
        }
        SharedPreferences.Editor result=prefs.edit().clear().putLong("checked",now);
        try {
            Release release=parse(source.fetch());
            if(release!=null)result.putInt("build",release.build).putString("version",release.version).putString("tag",release.tag);
            result.apply();
            return release;
        } catch(IOException|RuntimeException e){
            result.putBoolean("failed",true).apply();
            throw e;
        }
    }
}

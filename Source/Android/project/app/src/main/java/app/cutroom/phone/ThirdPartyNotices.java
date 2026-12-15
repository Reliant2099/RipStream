package app.cutroom.phone;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.res.AssetManager;
import java.io.IOException;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;

/** Only the packaged, allowlisted text files are readable through this dialog. */
final class ThirdPartyNotices {
    private static final String[][] DOCUMENTS = {
        {"Component overview", "Components"},
        {"GNU GPL 3.0", "GPL-3.0"},
        {"Apache 2.0", "Apache-2.0"},
        {"FFmpeg", "FFmpeg"},
        {"WebP and SharpYUV", "WebP"},
        {"Python", "Python"},
        {"QuickJS", "QuickJS"},
        {"yt-dlp", "yt-dlp"},
        {"Astring", "Astring"},
        {"Meriyah", "Meriyah"},
        {"Commons Codec", "commons-codec.jar-NOTICE", "commons-codec.jar-LICENSE"},
        {"Commons Compress", "commons-compress.jar-NOTICE", "commons-compress.jar-LICENSE"},
        {"Commons IO", "commons-io.jar-NOTICE", "commons-io.jar-LICENSE"},
        {"Commons Lang", "commons-lang3.jar-NOTICE", "commons-lang3.jar-LICENSE"},
        {"Jackson annotations", "jackson-annotations.jar-NOTICE", "jackson-annotations.jar-LICENSE"},
        {"Jackson core", "jackson-core.jar-NOTICE", "jackson-core.jar-LICENSE"},
        {"Jackson databind", "jackson-databind.jar-NOTICE", "jackson-databind.jar-LICENSE"}
    };

    static void show(Activity activity) {
        String[] names = new String[DOCUMENTS.length];
        for (int i = 0; i < names.length; i++) names[i] = DOCUMENTS[i][0];
        AlertDialog list = new AlertDialog.Builder(activity).setTitle("Third-party notices")
                .setItems(names, null).setPositiveButton("Done", null).show();
        // Keep the list and its scroll position behind the reader.
        list.getListView().setOnItemClickListener((parent, view, index, id) -> {
            String text;
            try {
                text = read(activity.getAssets(), index);
            } catch (IOException e) {
                text = "This notice is missing or unreadable in this build.";
            }
            new AlertDialog.Builder(activity).setTitle(names[index]).setMessage(text)
                    .setPositiveButton("Back", null).show();
        });
    }

    static String read(AssetManager assets, int index) throws IOException {
        StringBuilder text = new StringBuilder();
        String[] entry = DOCUMENTS[index];
        char[] block = new char[4096];
        for (int i = 1; i < entry.length; i++) {
            if (i > 1) text.append("\n\n");
            try (InputStreamReader input = new InputStreamReader(
                    assets.open("ripstream-notices/" + entry[i] + ".txt"), StandardCharsets.UTF_8)) {
                for (int n; (n = input.read(block)) != -1;) {
                    if (text.length() + n > 128 * 1024) throw new IOException("Notice too large");
                    text.append(block, 0, n);
                }
            }
        }
        return text.toString();
    }
}

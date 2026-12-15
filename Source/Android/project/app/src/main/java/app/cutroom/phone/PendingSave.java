package app.cutroom.phone;

import android.net.Uri;
import java.io.*;
import java.nio.file.*;

/** One app-private write-ahead record. Never stores the input document URI or title. */
final class PendingSave {
    final Uri destination;
    final String key;
    final long bytes;
    final String digest;

    PendingSave(Uri destination, String key, long bytes, String digest) throws IOException {
        if (!isDownload(destination.toString()) || bytes <= 0 ||
                (key != null && !key.matches("[0-3]:([a-zA-Z0-9_-]{11}|owner-[a-f0-9]{64}(:[a-f0-9]{64})?)")) ||
                !digest.matches("([a-f0-9]{64})?"))
            throw new IOException("Cannot verify the interrupted save. Check Downloads before retrying.");
        this.destination = destination;
        this.key = key;
        this.bytes = bytes;
        this.digest = digest;
    }

    static boolean isDownload(String uri) {
        return uri.matches("content://media/external(?:_primary)?/downloads/[0-9]+");
    }

    void write(File journal) throws IOException {
        File next = new File(journal.getParentFile(), journal.getName() + ".new");
        try (FileOutputStream raw = new FileOutputStream(next);
             DataOutputStream out = new DataOutputStream(raw)) {
            out.writeUTF(destination.toString());
            out.writeUTF(key == null ? "" : key);
            out.writeLong(bytes);
            out.writeUTF(digest);
            out.flush();
            raw.getFD().sync();
        }
        Files.move(next.toPath(), journal.toPath(), StandardCopyOption.ATOMIC_MOVE, StandardCopyOption.REPLACE_EXISTING);
    }

    static PendingSave read(File journal) throws IOException {
        try (DataInputStream in = new DataInputStream(new FileInputStream(journal))) {
            Uri dest = Uri.parse(in.readUTF());
            String key = in.readUTF();
            return new PendingSave(dest, key.isEmpty() ? null : key, in.readLong(), in.readUTF());
        }
    }

    // Only clean the flat files created by our media and ZIP workers inside the
    // app cache. Never descend into arbitrary directories or follow links.
    static void cleanScratch(File cache) {
        File[] items = cache.listFiles();
        if (items == null) return;
        for (File item : items) {
            String name = item.getName();
            if (name.matches("cutroom-import-[0-9]+\\.zip") && Files.isRegularFile(item.toPath(), LinkOption.NOFOLLOW_LINKS)) {
                item.delete();
            } else if (name.matches("cutroom-[a-f0-9]{8}(-[a-f0-9]{4}){3}-[a-f0-9]{12}") &&
                    Files.isDirectory(item.toPath(), LinkOption.NOFOLLOW_LINKS)) {
                File[] files = item.listFiles();
                if (files != null) for (File f : files) if (Files.isRegularFile(f.toPath(), LinkOption.NOFOLLOW_LINKS)) f.delete();
                item.delete();
            }
        }
    }
}

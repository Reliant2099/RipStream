import java.io.*;
import java.nio.file.*;
import java.security.MessageDigest;
import java.util.*;
import org.apache.commons.compress.archivers.zip.*;

/** Replace exactly five pinned libraries in the staged FFmpeg runtime.
 * Commons Compress preserves the Unix links used by the Android extractor. */
public final class WebpRuntime {
    private static final Set<String> LIBS = Set.of("libsharpyuv.so", "libwebp.so", "libwebpdecoder.so",
            "libwebpdemux.so", "libwebpmux.so");
    private record Hashes(String original, String rebuilt) {}

    private static void verify(byte[] bytes, String expected, String name) throws Exception {
        byte[] digest = MessageDigest.getInstance("SHA-256").digest(bytes);
        if (!HexFormat.of().formatHex(digest).equals(expected))
            throw new IOException("Unrecognized library " + name);
    }

    private static byte[] content(ZipFile archive, ZipArchiveEntry entry) throws IOException {
        try (InputStream in = archive.getInputStream(entry)) { return in.readAllBytes(); }
    }

    public static void main(String[] args) throws Exception {
        Path dir = Path.of(args[0]), runtime = Path.of(args[1]);
        Path next = runtime.resolveSibling("ffmpeg-rebuilt.zip");
        Map<String,Hashes> libraries = new HashMap<>();
        for (String row : Files.readAllLines(dir.resolve("libraries.lock"))) {
            String[] fields = row.split(" ");
            if (fields.length != 3 || !LIBS.contains(fields[2]) ||
                    libraries.put("usr/lib/" + fields[2], new Hashes(fields[0], fields[1])) != null)
                throw new IOException("Unexpected WebP library entry");
        }
        if (libraries.size() != LIBS.size()) throw new IOException("Incomplete WebP lock");

        Set<String> replaced = new HashSet<>();
        try (ZipFile source = ZipFile.builder().setPath(runtime).get()) {
            try (ZipArchiveOutputStream out = new ZipArchiveOutputStream(next.toFile())) {
                for (ZipArchiveEntry entry : Collections.list(source.getEntries())) {
                    String name = entry.getName();
                    Hashes hashes = libraries.get(name);
                    if (hashes == null) {
                        try (InputStream raw = source.getRawInputStream(entry)) {
                            out.addRawArchiveEntry(entry, raw);
                        }
                        continue;
                    }
                    if (entry.isUnixSymlink() || !replaced.add(name)) throw new IOException("Bad WebP entry " + name);
                    verify(content(source, entry), hashes.original(), name);
                    byte[] payload = Files.readAllBytes(dir.resolve("arm64-v8a").resolve(Path.of(name).getFileName()));
                    verify(payload, hashes.rebuilt(), name);
                    ZipArchiveEntry item = new ZipArchiveEntry(name);
                    item.setTime(entry.getTime());
                    item.setUnixMode(entry.getUnixMode());
                    out.putArchiveEntry(item);
                    out.write(payload);
                    out.closeArchiveEntry();
                }
            }
            if (!replaced.equals(libraries.keySet())) throw new IOException("Missing original WebP files");
            try (ZipFile result = ZipFile.builder().setPath(next).get()) {
                var output = result.getEntries();
                for (ZipArchiveEntry before : Collections.list(source.getEntries())) {
                    ZipArchiveEntry after = output.nextElement();
                    String name = before.getName();
                    if (!name.equals(after.getName()) || before.getUnixMode() != after.getUnixMode())
                        throw new IOException("Runtime name or permissions changed for " + name);
                    if (libraries.containsKey(name)) verify(content(result, after), libraries.get(name).rebuilt(), name);
                    else if (!Arrays.equals(content(source, before), content(result, after)))
                        throw new IOException("Unrelated runtime file changed " + name);
                }
                if (output.hasMoreElements()) throw new IOException("Unexpected extra runtime files");
            }
        }
        // The pinned wrapper compares the ZIP byte length to refresh an older installation.
        if (Files.size(next) == Files.size(runtime)) throw new IOException("FFmpeg would reuse the old extracted runtime");
        Files.move(next, runtime, StandardCopyOption.REPLACE_EXISTING);
        System.out.println("Verified five rebuilt ARM64 WebP libraries, original FFmpeg members and Unix links.");
    }
}

import java.io.*;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.nio.file.Path;
import java.util.*;
import java.util.zip.*;

/** Offline APK inspection. The extractor installs compressed .zip.so files as
 * runtimes, so checking only the outer APK or its ZIP offsets misses libraries. */
public final class NativePages {
    private static final int PAGE = 16384;
    private static final int MAX_ENTRY = 128 << 20;
    private int remaining = 512 << 20;
    int binaries;
    final List<String> incompatible = new ArrayList<>();

    static NativePages inspect(Path apk) throws IOException {
        NativePages report = new NativePages();
        try (ZipFile zip = new ZipFile(apk.toFile())) {
            for (var entry : Collections.list(zip.entries())) {
                if (entry.isDirectory() || !entry.getName().startsWith("lib/")) continue;
                try (InputStream in = zip.getInputStream(entry)) {
                    report.member(entry.getName(), in, 0);
                }
            }
        }
        if (report.binaries == 0) throw new IOException("No native binaries found in APK");
        return report;
    }

    private void member(String name, InputStream in, int depth) throws IOException {
        if (depth > 3) throw new IOException("Too many nested archives in " + name);
        byte[] data = in.readNBytes(Math.min(remaining, MAX_ENTRY) + 1);
        if (data.length > MAX_ENTRY || (remaining -= data.length) < 0) throw new IOException("Oversized native payload");
        if (name.endsWith(".zip.so") || (data.length >= 4 && data[0] == 'P' && data[1] == 'K' && data[2] == 3 && data[3] == 4)) {
            int before = binaries;
            try (ZipInputStream nested = new ZipInputStream(new ByteArrayInputStream(data))) {
                for (ZipEntry e; (e = nested.getNextEntry()) != null;)
                    if (!e.isDirectory()) member(name + "!/" + e.getName(), nested, depth + 1);
            }
            if (name.endsWith(".zip.so") && binaries == before) throw new IOException("Empty native runtime " + name);
        } else if (data.length >= 4 && data[0] == 127 && data[1] == 'E' && data[2] == 'L' && data[3] == 'F') {
            checkElf(name, data);
        } else if (depth == 0 || name.matches(".*\\.so(\\.[0-9]+)*")) {
            // Upstream ZIPs also contain short symlinks to versioned libraries.
            if (depth == 0 || data.length > 255 ||
                    !new String(data, StandardCharsets.US_ASCII).matches("[-A-Za-z0-9_+./]+\\.so(\\.[0-9]+)*"))
                throw new IOException("Bad native payload " + name);
        }
    }

    private void checkElf(String name, byte[] data) throws IOException {
        ByteBuffer elf = ByteBuffer.wrap(data).order(ByteOrder.LITTLE_ENDIAN);
        if (data.length < 64 || data[4] != 2 || data[5] != 1 || elf.getShort(18) != 183)
            throw new IOException("Expected a little-endian ARM64 ELF in " + name);
        long offset = elf.getLong(32);
        int size = Short.toUnsignedInt(elf.getShort(54)), count = Short.toUnsignedInt(elf.getShort(56));
        if (offset < 64 || size != 56 || count == 0 || offset > data.length - (long)size * count)
            throw new IOException("Invalid program headers in " + name);
        boolean load = false, ok = true;
        for (int n = 0; n < count; n++) {
            int p = (int)offset + n * size;
            if (elf.getInt(p) != 1) continue; // PT_LOAD
            load = true;
            long file = elf.getLong(p + 8), address = elf.getLong(p + 16);
            long bytes = elf.getLong(p + 32), alignment = elf.getLong(p + 48);
            if (file < 0 || bytes < 0 || file > data.length - bytes)
                throw new IOException("Invalid load segment in " + name);
            if (alignment < PAGE || (alignment & (alignment - 1)) != 0 || ((file ^ address) & (PAGE - 1)) != 0)
                ok = false;
        }
        if (!load) throw new IOException("Missing PT_LOAD in " + name);
        binaries++;
        if (!ok) incompatible.add(name);
    }

    public static void main(String[] args) throws IOException {
        boolean reportOnly = args.length == 2 && args[1].equals("--report-only");
        if (args.length != 1 && !reportOnly) throw new IllegalArgumentException("Expected one APK path");
        NativePages result = inspect(Path.of(args[0]));
        for (String name : result.incompatible) System.out.println("16 KB incompatible PT_LOAD in " + name);
        System.out.printf("Scanned %d ARM64 binaries, %d incompatible with 16 KB pages.%n",
                result.binaries, result.incompatible.size());
        if (!result.incompatible.isEmpty()) {
            if (!reportOnly) System.exit(2);
            System.out.println("WARNING: Private test build only. Hold release until all native binaries support 16 KB pages.");
        }
    }
}

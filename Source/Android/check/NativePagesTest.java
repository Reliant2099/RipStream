import java.io.*;
import java.nio.*;
import java.nio.file.*;
import java.util.*;
import java.util.zip.*;
import org.junit.Test;
import static org.junit.Assert.*;

public class NativePagesTest {
    static byte[] elf(long alignment, long address) {
        ByteBuffer buf = ByteBuffer.allocate(176).order(ByteOrder.LITTLE_ENDIAN);
        buf.put(new byte[]{127, 'E', 'L', 'F', 2, 1});
        buf.putShort(18, (short)183).putLong(32, 64).putShort(54, (short)56).putShort(56, (short)2);
        buf.putInt(64, 1).putLong(64 + 48, 16384);
        buf.putInt(120, 1).putLong(120 + 16, address).putLong(120 + 48, alignment);
        return buf.array();
    }

    static byte[] zip(Map<String,byte[]> members) throws IOException {
        ByteArrayOutputStream stream = new ByteArrayOutputStream();
        try (ZipOutputStream out = new ZipOutputStream(stream)) {
            for (var item : members.entrySet()) {
                out.putNextEntry(new ZipEntry(item.getKey()));
                out.write(item.getValue());
                out.closeEntry();
            }
        }
        return stream.toByteArray();
    }

    static NativePages inspect(byte[] apk) throws IOException {
        Path temp = Files.createTempFile("native-pages", ".apk");
        try { return NativePages.inspect(Files.write(temp, apk)); }
        finally { Files.delete(temp); }
    }

    @Test public void packagedApkUsesReviewedRuntimesAndPassesStrictInspection() throws Exception {
        Path apk = Path.of("../pack/RipStream-unsigned.apk");
        NativePages result = NativePages.inspect(apk);
        assertEquals(81, result.binaries);
        assertTrue(result.incompatible.toString(), result.incompatible.isEmpty());
        try (ZipFile outer = new ZipFile(apk.toFile())) {
            for (String n : List.of("NativeAV", "NativePython", "GPL-3.0", "Components"))
                assertNotNull(outer.getEntry("assets/ripstream-notices/" + n + ".txt"));
            for (String name : List.of("ffmpeg", "python")) {
                Set<String> seen = new HashSet<>();
                try (ZipInputStream inner = new ZipInputStream(outer.getInputStream(
                        outer.getEntry("lib/arm64-v8a/lib" + name + ".zip.so")))) {
                    for (ZipEntry item; (item = inner.getNextEntry()) != null;) {
                        String path = item.getName();
                        assertTrue(path.startsWith("usr/") && !path.contains(".."));
                        assertFalse(path.contains("cffi"));
                        assertTrue(seen.add(path));
                    }
                }
                if (name.equals("python")) {
                    assertTrue(seen.contains("usr/lib/libpython3.14.so"));
                    assertTrue(seen.contains("usr/etc/tls/cert.pem"));
                } else {
                    assertEquals(8, seen.size());
                    assertTrue(seen.contains("usr/lib/libavcodec.so"));
                }
            }
        }
    }

    @Test public void checksEverySegmentInOuterAndNestedBinaries() throws Exception {
        String top = "lib/arm64-v8a/tool.so", runtime = "lib/arm64-v8a/runtime.zip.so";
        assertTrue(inspect(zip(Map.of(top, elf(16384, 16384)))).incompatible.isEmpty());
        byte[] nested = zip(Map.of("usr/lib/good.so.1", elf(65536, 65536),
                "usr/lib/good.so", "good.so.1".getBytes(),
                "usr/lib/offset.so", elf(16384, 4096),
                "usr/lib/align.so", elf(4096, 0)));
        NativePages result = inspect(zip(Map.of(runtime, nested, top, elf(4096, 4096))));
        assertEquals(4, result.binaries);
        assertEquals(Set.of(top, runtime+"!/usr/lib/align.so", runtime+"!/usr/lib/offset.so"),
                new HashSet<>(result.incompatible));
    }

    @Test public void malformedOrMissingNativeCodeIsNeverACleanScan() throws Exception {
        String path = "lib/arm64-v8a/invalid.zip.so";
        assertThrows(IOException.class, ()->inspect(zip(Map.of())));
        assertThrows(IOException.class, ()->inspect(zip(Map.of(path, new byte[]{'P','K'}))));
        assertThrows(IOException.class, ()->inspect(zip(Map.of(path, zip(Map.of("bad.so", new byte[]{127,'E','L','F'}))))));
        byte[] malformed = elf(16384, 0);
        ByteBuffer.wrap(malformed).order(ByteOrder.LITTLE_ENDIAN).putLong(32,Long.MAX_VALUE);
        assertThrows(IOException.class, ()->inspect(zip(Map.of(path, zip(Map.of("bad.so", malformed))))));
    }
}

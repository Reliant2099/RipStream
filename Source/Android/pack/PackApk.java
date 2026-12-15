import com.android.apksig.ApkSigner;
import com.android.apksig.ApkVerifier;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.security.cert.X509Certificate;
import java.util.*;
import java.util.zip.*;

/** Windows build helper only. No signing material is ever put in the APK. */
public final class PackApk {
    private static final String ABI = "arm64-v8a";
    private static final Set<String> NATIVE = Set.of(
            "libpython.so", "libpython.zip.so", "libqjs.so",
            "libffmpeg.so", "libffmpeg.zip.so", "libffprobe.so");
    private static final String ARSC = "resources.arsc";
    private static final List<String> NOTICES = List.of("Apache-2.0", "Astring", "Components",
            "GPL-3.0", "Meriyah", "NativeAV", "NativePython", "yt-dlp");
    private static final String PRIVATE_BETA_CERT = "e0d96d026a9ad24ff987b30f477d4dc98ec6d0ec71d3eb301ce8ba966d5e116d";
    private static final String ORIGINAL_CERT = "79d1d578e171cf234178c400e9066801bd1c2bfb55a41b42ef3907b476b555ff";

    private static void write(ZipOutputStream out, String name, InputStream input) throws IOException {
        if (name.isBlank() || name.startsWith("/") || name.indexOf('\\') >= 0 || name.contains("../"))
            throw new IOException("Invalid archive path " + name);
        ZipEntry entry = new ZipEntry(name);
        if (name.equals(ARSC)) {
            // First entry starts at byte 0. Its fixed 30-byte header plus 14-byte
            // name gives a 4-byte aligned offset of 44 as required by Android 11+.
            byte[] data = input.readAllBytes();
            CRC32 sum = new CRC32();
            sum.update(data);
            entry.setMethod(ZipEntry.STORED);
            entry.setSize(data.length);
            entry.setCompressedSize(data.length);
            entry.setCrc(sum.getValue());
            out.putNextEntry(entry);
            out.write(data);
        } else {
            // The .zip.so payloads are already compressed. Using DEFLATED on
            // every native asset forces PackageManager extraction at install.
            out.setLevel(name.endsWith(".zip.so") ? Deflater.NO_COMPRESSION : Deflater.BEST_SPEED);
            out.putNextEntry(entry);
            input.transferTo(out);
        }
        out.closeEntry();
    }

    private static void write(ZipOutputStream out, String name, Path file) throws IOException {
        try (InputStream in = Files.newInputStream(file)) { write(out, name, in); }
    }

    private static Map<String,byte[]> loadManual(Path folder) throws IOException {
        byte[] html = Files.readAllBytes(folder.resolve("RipStream User Manual.html"));
        byte[] pdf = Files.readAllBytes(folder.resolve("proof.pdf"));
        String page = new String(html, StandardCharsets.UTF_8);
        if (page.split("<article id=\"", -1).length != 15 || !page.contains("Content-Security-Policy"))
            throw new IOException("Expected the complete 14-chapter offline manual");
        for (String id : List.of("android", "links", "uploads", "help"))
            if (!page.contains("<article id=\"" + id + "\""))
                throw new IOException("Missing manual chapter " + id);
        String document = new String(pdf, StandardCharsets.ISO_8859_1);
        if (!document.startsWith("%PDF-") || !document.trim().endsWith("%%EOF"))
            throw new IOException("Missing or incomplete manual PDF");
        Map<String,byte[]> guide = new LinkedHashMap<>();
        guide.put("assets/manual/index.html", html);
        guide.put("assets/manual/RipStream-User-Manual.pdf", pdf);
        return guide;
    }

    private static void assemble(Path dir, Path notices, Path unsigned, Map<String,byte[]> guide, String[] libs) throws Exception {
        try (ZipFile resources = new ZipFile(dir.resolve("resources.apk").toFile());
             ZipOutputStream out = new ZipOutputStream(new BufferedOutputStream(Files.newOutputStream(unsigned)))) {
            var arsc = Objects.requireNonNull(resources.getEntry(ARSC));
            write(out, ARSC, resources.getInputStream(arsc));
            for (var e : Collections.list(resources.entries())) {
                if (e.isDirectory() || e.getName().equals(ARSC)) continue;
                write(out, e.getName(), resources.getInputStream(e));
            }
            try (var files = Files.list(dir.resolve("dex"))) {
                for (Path f : files.sorted().toList()) {
                    String name = f.getFileName().toString();
                    if (name.matches("classes[0-9]*\\.dex")) write(out, name, f);
                }
            }
            for (String name : new TreeSet<>(NATIVE))
                write(out, "lib/" + ABI + "/" + name, dir.resolve("jni").resolve(ABI).resolve(name));
            for (var entry : guide.entrySet())
                write(out, entry.getKey(), new ByteArrayInputStream(entry.getValue()));
            for (String name : NOTICES) {
                Path notice = notices.resolve(name + ".txt");
                if (!Files.isRegularFile(notice) || Files.size(notice) == 0)
                    throw new IOException("Missing component notice " + name);
                write(out, "assets/ripstream-notices/" + notice.getFileName(), notice);
            }
            for (String jar : libs) {
                try (ZipFile lib = new ZipFile(jar)) {
                    for (var e : Collections.list(lib.entries())) {
                        String name = e.getName();
                        if (e.isDirectory()) continue;
                        if (name.startsWith("META-INF/services/") || name.endsWith(".kotlin_builtins"))
                            write(out, name, lib.getInputStream(e));
                        if (name.matches("META-INF/(NOTICE|LICENSE)(\\.txt)?"))
                            write(out, "assets/ripstream-notices/" + Path.of(jar).getFileName() + "-"
                                    + name.substring(9).replace(".txt", "") + ".txt", lib.getInputStream(e));
                    }
                }
            }
        }
    }

    private static String sha256(byte[] content) throws Exception {
        return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(content));
    }

    private static void verify(Path signed, X509Certificate expected) throws Exception {
        var result = new ApkVerifier.Builder(signed.toFile()).setMinCheckedPlatformVersion(24).build().verify();
        if (!result.isVerified() || !result.isVerifiedUsingV2Scheme() || !result.isVerifiedUsingV3Scheme()
                || !result.getSignerCertificates().contains(expected))
            throw new SecurityException("Signature verification failed " + result.getErrors() + " v2="
                    +result.isVerifiedUsingV2Scheme()+" v3="+result.isVerifiedUsingV3Scheme());
        System.out.println("Verified APK signatures v2 and v3.");
        System.out.println("Signing certificate SHA-256 " + sha256(expected.getEncoded()));
    }

    private static void verifyPayload(Path signed, Path sourceYt, Map<String,byte[]> guide) throws Exception {
        try (ZipFile file = new ZipFile(signed.toFile())) {
            for (var entry : guide.entrySet()) {
                ZipEntry item = file.getEntry(entry.getKey());
                if (item == null || !Arrays.equals(entry.getValue(), file.getInputStream(item).readAllBytes()))
                    throw new IOException("Missing or altered manual " + entry.getKey());
            }
            System.out.println("Verified exact HTML and PDF manual assets.");
            for (String name : NOTICES) {
                ZipEntry notice = file.getEntry("assets/ripstream-notices/" + name + ".txt");
                if (notice == null || notice.getSize() <= 0) throw new IOException("Missing packaged notice " + name);
            }
            for (String path : List.of("AndroidManifest.xml", ARSC, "classes.dex", "res/raw/ytdlp"))
                if (file.getEntry(path) == null || file.getEntry(path).getSize() <= 0)
                    throw new IOException("Missing Android entry " + path);
            var media = file.getEntry("res/raw/ytdlp");
            if (!MessageDigest.isEqual(Files.readAllBytes(sourceYt), file.getInputStream(media).readAllBytes()))
                throw new IOException("yt-dlp resource changed");
            for (String name : NATIVE) {
                ZipEntry e = file.getEntry("lib/" + ABI + "/" + name);
                if (e == null || e.getMethod() != ZipEntry.DEFLATED || e.getSize() < 1000)
                    throw new IOException("Bad native payload " + name);
                byte[] header = file.getInputStream(e).readNBytes(20);
                if (name.endsWith(".zip.so")) {
                    if (header[0] != 'P' || header[1] != 'K') throw new IOException("Invalid ZIP runtime");
                } else if (header[0] != 127 || header[1] != 'E' || header[2] != 'L' || header[3] != 'F'
                        || header[4] != 2 || (header[18] & 255) != 183 || header[19] != 0) {
                    throw new IOException("Invalid AArch64 binary " + name);
                }
            }
            if (file.getEntry(ARSC).getMethod() != ZipEntry.STORED) throw new IOException("Compressed resources");
        }
        try (InputStream raw = Files.newInputStream(signed)) {
            byte[] header = raw.readNBytes(30);
            int nameLength = (header[26] & 255) + ((header[27] & 255) << 8);
            int extraLength = (header[28] & 255) + ((header[29] & 255) << 8);
            String name = new String(raw.readNBytes(nameLength), StandardCharsets.US_ASCII);
            if (!name.equals(ARSC) || (30 + nameLength + extraLength) % 4 != 0)
                throw new IOException("Misaligned Android resources");
        }
        System.out.println("Verified ARM64 binaries, yt-dlp and aligned resources.");
    }

    public static void main(String[] args) throws Exception {
        Path dir = Path.of(args[0]);
        Path key = Path.of(args[1]);
        Path unsigned = dir.resolve("unsigned.apk");
        Path signed = dir.resolve("verified.apk");
        var guide = loadManual(Path.of(args[4]));
        assemble(dir, Path.of(args[2]), unsigned, guide, Arrays.copyOfRange(args, 5, args.length));
        if (args[1].equals("--unsigned")) {
            verifyPayload(unsigned, Path.of(args[3]), guide);
            System.out.println("Unsigned build only. No signing key used. This APK cannot be installed.");
            return;
        }

        boolean beta = Boolean.getBoolean("ripstream.privateBeta");
        char[] password = (beta ? Objects.requireNonNull(System.getenv("RIPSTREAM_SIGN_INPUT")) : "android").toCharArray();
        KeyStore store = KeyStore.getInstance("PKCS12");
        PrivateKey priv;
        X509Certificate cert;
        try (InputStream in = Files.newInputStream(key)) {
            store.load(in, password);
            cert = (X509Certificate)store.getCertificate("cutroomdebug");
            if (cert == null || !sha256(cert.getEncoded()).equals(beta ? PRIVATE_BETA_CERT : ORIGINAL_CERT))
                throw new SecurityException("Wrong signing certificate for this Android build");
            cert.checkValidity();
            priv = (PrivateKey)store.getKey("cutroomdebug", password);
        } finally { Arrays.fill(password, '\0'); }
        var config = new ApkSigner.SignerConfig.Builder("CUTROOM", new com.android.apksig.KeyConfig.Jca(priv), List.of(cert)).build();
        new ApkSigner.Builder(List.of(config))
            .setInputApk(unsigned.toFile()).setOutputApk(signed.toFile())
            .setMinSdkVersion(24).setV1SigningEnabled(false).setV2SigningEnabled(true)
            .setV3SigningEnabled(true).setV4SigningEnabled(false).build().sign();
        verify(signed, cert);
        verifyPayload(signed, Path.of(args[3]), guide);
    }
}

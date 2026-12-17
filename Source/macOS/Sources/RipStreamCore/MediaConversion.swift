import Foundation

private struct Inspection: Decodable {
    struct Track: Decodable {
        struct Disposition: Decodable { let attached_pic: Int? }
        let codec_type: String?
        let codec_name: String?
        let width: Int?
        let height: Int?
        let disposition: Disposition?
    }
    struct Container: Decodable { let duration: String? }
    let format: Container?
    let streams: [Track]

    var duration: Double? {
        guard let text = format?.duration, let seconds = Double(text), seconds.isFinite, seconds > 0
        else { return nil }
        return seconds
    }

    var audio: String? { streams.first { $0.codec_type == "audio" }?.codec_name }
    var video: Track? {
        streams.first { $0.codec_type == "video" && $0.disposition?.attached_pic != 1 && $0.codec_name != nil }
    }
}

extension MediaTools {
    // Restrict the actual demuxer, even for renamed playlists or concat files.
    private static let inputFlags = [
        "-v", "error", "-protocol_whitelist", "file", "-format_whitelist",
        "mov,mp4,m4a,3gp,3g2,mj2,matroska,webm,wav,mp3,aac,flac,ogg,avi,mpeg,mpegts,mpegvideo,caf,aiff,asf,asf_o,flv"
    ]

    private func inspect(_ file: URL, in directory: URL, failure: MediaToolFailure) async throws -> Inspection {
        guard let ffprobe else { throw MediaToolFailure.missingTools }
        let args = Self.inputFlags + ["-show_entries",
            "stream=codec_name,codec_type,width,height:stream_disposition=attached_pic:format=duration",
            "-of", "json", "-i", file.path]
        let result = try await MediaProcess.run(ffprobe, args, in: directory)
        guard result.status == 0,
              let info = try? JSONDecoder().decode(Inspection.self, from: result.output)
        else { throw failure }
        return info
    }

    func convert(_ input: URL, options: ExportOptions, in directory: URL,
                 progress: @escaping @Sendable (String) -> Void) async throws -> URL {
        guard let ffmpeg else { throw MediaToolFailure.missingTools }
        progress("Checking recording…")
        let source = try await inspect(input, in: directory, failure: .source)
        guard source.audio != nil || source.video != nil else { throw MediaToolFailure.source }
        if options.kind.audioOnly && source.audio == nil { throw MediaToolFailure.noAudio }
        if !options.kind.audioOnly && source.video == nil { throw MediaToolFailure.noVideo }
        if let duration = source.duration, options.start >= duration { throw MediaToolFailure.trim }
        let duration = min(options.end ?? .infinity, source.duration ?? .infinity) - options.start

        for ext in options.extensions(audioCodec: source.audio) {
            let output = directory.appendingPathComponent("export." + ext)
            var args = ["-nostdin", "-nostats", "-hide_banner", "-n", "-abort_on", "empty_output",
                        "-progress", "pipe:1"] + Self.inputFlags
            if options.start > 0 { args += ["-ss", Self.timestamp(options.start)] }
            args += ["-i", input.path]
            if let end = options.end { args += ["-t", Self.timestamp(end - options.start)] }
            args += ["-map_metadata", "-1", "-map_chapters", "-1"]
            args += options.kind.audioOnly ? ["-map", "0:a:0", "-vn"] : ["-map", "0:V:0", "-map", "0:a:0?"]
            args += options.codecArguments + [output.path]
            let remux = options.kind == .bestVideo || options.kind == .bestAudio
            let phase = (remux ? "Preparing " : "Converting to ") + ext.uppercased()
            progress(phase + (duration.isFinite ? " · 0%" : "…"))
            let result = try await MediaProcess.run(ffmpeg, args, in: directory, outputLimit: 0) { line in
                guard line.hasPrefix("out_time_us="), let time = Int64(line.dropFirst(12)),
                      time >= 0, duration.isFinite, duration > 0 else { return }
                let percent = min(99, Double(time) / 10_000 / duration)
                progress("\(phase) · \(Int(percent))%")
            }
            guard result.status == 0 else { continue } // Copying some codecs needs another container.
            progress("Verifying \(ext.uppercased())…")
            guard Self.isRegularOutput(output) else { throw MediaToolFailure.verification }
            let info = try await inspect(output, in: directory, failure: .verification)
            guard info.duration != nil,
                  options.kind.audioOnly ? info.video == nil : info.video != nil,
                  source.audio == nil || info.audio != nil,
                  options.kind != .mp3 || info.audio == "mp3",
                  options.kind != .mp4 || (info.video?.codec_name == "h264" && (info.audio == nil || info.audio == "aac"))
            else { throw MediaToolFailure.verification }
            if options.kind == .mp4, options.quality > 0,
               let width = info.video?.width, let height = info.video?.height, min(width, height) > options.quality {
                throw MediaToolFailure.verification
            }
            return output
        }
        throw MediaToolFailure.conversion
    }

    private static func timestamp(_ seconds: Double) -> String {
        String(format: "%.3f", locale: Locale(identifier: "en_US_POSIX"), seconds)
    }
}

private extension ExportOptions {
    func extensions(audioCodec: String?) -> [String] {
        switch kind {
        case .mp3, .mp4: return [kind.rawValue]
        case .bestVideo: return ["mp4", "mkv"]
        case .bestAudio:
            switch audioCodec {
            case "aac", "alac": return ["m4a", "mka"]
            case "opus": return ["opus", "mka"]
            case "mp3": return ["mp3", "mka"]
            default: return ["mka"]
            }
        }
    }

    var codecArguments: [String] {
        switch kind {
        case .bestVideo, .bestAudio: return ["-c", "copy"]
        case .mp3:
            return ["-c:a", "libmp3lame", "-b:a", "\(quality == 0 ? 320 : quality)k",
                    "-ar", "48000", "-ac", "2", "-id3v2_version", "3"]
        case .mp4:
            // Match Windows for portrait clips. Cap the short edge without
            // upscaling, and round the dimensions down to even pixels.
            var height = "min(ih,iw/dar)"
            if quality > 0 { height = "min(\(height),\(quality)*max(1,1/dar))" }
            let filter = "scale=w='max(2,2*trunc(\(height)*dar/2+0.000001))'" +
                ":h='max(2,2*trunc(\(height)/2+0.000001))':flags=lanczos,setsar=1"
            return ["-vf", filter, "-c:v", "libx264", "-preset", "veryfast", "-crf", "18",
                    "-pix_fmt", "yuv420p", "-g", "48", "-c:a", "aac", "-b:a", "192k",
                    "-ar", "48000", "-ac", "2", "-movflags", "+faststart"]
        }
    }
}

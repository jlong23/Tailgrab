using NAudio.Wave;
using NLog;
using System.IO;

namespace Tailgrab.Clients.Audio
{
    /// <summary>
    /// Handles decoding of WAV, MP3, and OGG audio formats to a standard wave stream.
    /// Detects the actual audio format from file header and returns decoded audio stream with correct WaveFormat.
    /// </summary>
    public class AudioDecoder
    {
        private static readonly Logger _Logger = LogManager.GetCurrentClassLogger();

        /// <summary>
        /// Decodes audio file (WAV, MP3, OGG) and returns a wave stream with correct format.
        /// All formats are decoded to PCM wave format suitable for playback.
        /// </summary>
        /// <param name="audioBytes">Raw audio file bytes</param>
        /// <param name="fileExtension">File extension (.wav, .mp3, .ogg). If null, auto-detects from byte signature.</param>
        /// <returns>Decoded IWaveProvider with correct WaveFormat, or null if decoding fails</returns>
        public static IWaveProvider? DecodeAudio(byte[] audioBytes, string? fileExtension = null)
        {
            if (audioBytes == null || audioBytes.Length == 0)
            {
                _Logger.Warn("Audio bytes are null or empty");
                return null;
            }

            try
            {
                // Auto-detect format if extension not provided
                if (string.IsNullOrEmpty(fileExtension))
                {
                    fileExtension = "." + DetectFormat(audioBytes);
                }

                string ext = fileExtension.ToLowerInvariant().TrimStart('.');

                return ext switch
                {
                    "wav" => DecodeWav(audioBytes),
                    "mp3" => DecodeMp3(audioBytes),
                    "ogg" => DecodeOgg(audioBytes),
                    "unknown" => throw new NotSupportedException("Audio format could not be detected"),
                    _ => throw new NotSupportedException($"Audio format '{ext}' is not supported")
                };
            }
            catch (Exception ex)
            {
                _Logger.Error($"Error decoding audio: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Decodes WAV file from bytes using WaveFileReader.
        /// WaveFileReader automatically parses headers and detects the correct format.
        /// </summary>
        private static IWaveProvider? DecodeWav(byte[] wavBytes)
        {
            try
            {
                var memoryStream = new MemoryStream(wavBytes);
                var waveFileReader = new WaveFileReader(memoryStream);

                _Logger.Debug($"WAV format detected: {waveFileReader.WaveFormat.SampleRate}Hz, " +
                    $"{waveFileReader.WaveFormat.BitsPerSample}bit, {waveFileReader.WaveFormat.Channels}ch");

                return waveFileReader;
            }
            catch (Exception ex)
            {
                _Logger.Error($"Failed to decode WAV: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Decodes MP3 file from bytes using Mp3FileReader.
        /// </summary>
        private static IWaveProvider? DecodeMp3(byte[] mp3Bytes)
        {
            try
            {
                var memoryStream = new MemoryStream(mp3Bytes);
                var mp3FileReader = new Mp3FileReader(memoryStream);

                // Convert to PCM for consistent output
                var pcmStream = WaveFormatConversionStream.CreatePcmStream(mp3FileReader);

                _Logger.Debug($"MP3 decoded to: {pcmStream.WaveFormat.SampleRate}Hz, " +
                    $"{pcmStream.WaveFormat.BitsPerSample}bit, {pcmStream.WaveFormat.Channels}ch");

                return pcmStream;
            }
            catch (Exception ex)
            {
                _Logger.Error($"Failed to decode MP3: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Decodes OGG Vorbis file from bytes using VorbisWaveReader.
        /// Requires NAudio.Vorbis NuGet package.
        /// </summary>
        private static IWaveProvider? DecodeOgg(byte[] oggBytes)
        {
            try
            {
                // Check if NAudio.Vorbis is available by trying to use it dynamically
                var vorbisType = Type.GetType("NAudio.Vorbis.VorbisWaveReader, NAudio.Vorbis");
                if (vorbisType == null)
                {
                    _Logger.Warn("NAudio.Vorbis package not found. OGG support requires 'NAudio.Vorbis' NuGet package.");
                    return null;
                }

                var memoryStream = new MemoryStream(oggBytes);

                // Create VorbisWaveReader via reflection
                var vorbisReader = Activator.CreateInstance(vorbisType, memoryStream) as IWaveProvider;

                if (vorbisReader == null)
                {
                    _Logger.Error("Failed to create VorbisWaveReader instance");
                    return null;
                }

                _Logger.Debug($"OGG decoded to: {vorbisReader.WaveFormat.SampleRate}Hz, " +
                    $"{vorbisReader.WaveFormat.BitsPerSample}bit, {vorbisReader.WaveFormat.Channels}ch");

                return vorbisReader;
            }
            catch (Exception ex)
            {
                _Logger.Error($"Failed to decode OGG: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Detects audio format from file content signature (magic bytes).
        /// </summary>
        public static string DetectFormat(byte[] audioBytes)
        {
            if (audioBytes == null || audioBytes.Length < 4)
                return "unknown";

            // WAV signature: "RIFF"
            if (audioBytes[0] == 0x52 && audioBytes[1] == 0x49 && 
                audioBytes[2] == 0x46 && audioBytes[3] == 0x46)
                return "wav";

            // MP3 signature: "ID3" (v2.x) or Frame sync 0xFF 0xFB/0xFA
            if (audioBytes[0] == 0x49 && audioBytes[1] == 0x44 && audioBytes[2] == 0x33)
                return "mp3";
            if (audioBytes[0] == 0xFF && (audioBytes[1] == 0xFB || audioBytes[1] == 0xFA))
                return "mp3";

            // OGG Vorbis signature: "OggS"
            if (audioBytes[0] == 0x4F && audioBytes[1] == 0x67 && 
                audioBytes[2] == 0x67 && audioBytes[3] == 0x53)
                return "ogg";

            return "unknown";
        }
    }
}

using NLog;
using System.IO;
using System.Media;
using Tailgrab.Clients.Audio;
using Tailgrab.Clients.Omnivoice;
using Tailgrab.Common;

namespace Tailgrab.Manager
{
    /// <summary>
    /// Central sound playback helper. Call from anywhere in the solution:
    /// <code>SoundManager.PlaySound("Asterisk");</code>
    /// or
    /// <code>SoundManager.PlaySound("notification");</code>
    /// which will look for ./sounds/notification.wav|.mp3|.ogg
    /// </summary>
    public class SoundManager
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly string[] allSystemSounds = { "*NONE", "Asterisk", "Beep", "Exclamation", "Warning", "Hand", "Error", "Question" };

        private readonly ServiceRegistry _ServiceRegistry;

        #region Configuration
        public static bool EnableSounds
        {
            get => ConfigStore.GetStoredKeyBool(CommonConst.Registry_Sound_Enabled, false);
            set => ConfigStore.PutStoredKeyBool(CommonConst.Registry_Sound_Enabled, value);
        }

        #endregion

        public SoundManager(ServiceRegistry serviceRegistry)
        {
            this._ServiceRegistry = serviceRegistry;
        }

        /// <summary>
        /// Enumerate available sound base filenames (without extension) from the ./sounds directory.
        /// Looks for files with extensions: .wav, .mp3, .ogg and returns a distinct, ordered list.
        /// </summary>
        public List<string> GetAvailableSounds()
        {
            try
            {
                var soundsDir = Path.Combine(CommonConst.APPLICATION_LOCAL_DATA_PATH, "sounds");
                if (Directory.Exists(soundsDir))
                {

                    var exts = new[] { ".wav", ".mp3", ".ogg" };
                    var files = Directory.EnumerateFiles(soundsDir)
                        .Where(f => exts.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
                        .Select(f => Path.GetFileNameWithoutExtension(f))
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    files = allSystemSounds
                        .Concat(files)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    return files;
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Failed to enumerate sounds directory");
            }

            return new List<string>();
        }

        public void PlayAlertSound(string alertKey, AlertTypeEnum alertType)
        {
            if (!EnableSounds) return;

            string key = CommonConst.ConfigRegistryPath + "\\" + alertKey + "\\" + alertType.ToString();
            string soundSetting = ConfigStore.GetStoredKeyString(key, CommonConst.Sound_Alert_Key) ?? "Hand";
            PlaySound(soundSetting);
        }

        /// <summary>
        /// Play a system alert sound or a file under the local "sounds" directory.
        /// Recognised system names (case-insensitive): Asterisk, Beep, Exclamation, Hand, Question
        /// If the name does not match a system sound, it is treated as a base filename and looked up
        /// under the "sounds" directory (AppContext.BaseDirectory + "sounds"). Supported extensions
        /// (checked in order): .wav, .mp3, .ogg
        /// </summary>
        /// <param name="name">System code or base filename</param>
        public void PlaySound(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            if (!EnableSounds) return;

            // System sounds
            switch (name.Trim().ToLowerInvariant())
            {
                case "asterisk":
                    SystemSounds.Asterisk.Play();
                    return;
                case "beep":
                    SystemSounds.Beep.Play();
                    return;
                case "exclamation":
                case "warning":
                    SystemSounds.Exclamation.Play();
                    return;
                case "hand":
                case "error":
                    SystemSounds.Hand.Play();
                    return;
                case "question":
                    SystemSounds.Question.Play();
                    return;
            }

            // Treat as filename under ./sounds
            PlaySoundFromApplicationPath(name);
        }

        public void PlaySoundFromApplicationPath(string soundFileName)
        {
            if (!EnableSounds) return;
    
            try
            {
                var soundsDir = Path.Combine(CommonConst.APPLICATION_LOCAL_DATA_PATH, "sounds");

                string candidate = soundFileName;
                // If an absolute or relative path was passed, respect it
                if (Path.IsPathRooted(candidate))
                {
                    if (File.Exists(candidate))
                    {
                        PlayFile(candidate);
                        return;
                    }
                }
                else
                {
                    // search for file with supported extensions
                    var exts = new[] { ".wav", ".mp3", ".ogg" };
                    foreach (var ext in exts)
                    {
                        var path = Path.Combine(soundsDir, candidate + ext);
                        if (File.Exists(path))
                        {
                            PlayFile(path);
                            return;
                        }
                    }

                    // also allow candidate to already include extension inside sounds dir
                    var direct = Path.Combine(soundsDir, candidate);
                    if (File.Exists(direct))
                    {
                        PlayFile(direct);
                        return;
                    }
                }

                Logger.Warn($"Sound file not found for '{soundFileName}' in '{soundsDir}'");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Failed to play sound '{soundFileName}'");
            }
        }


        private void PlayFile(string path)
        {
            if (!File.Exists(path))
            {
                Logger.Warn($"Audio file not found: {path}");
                return;
            }

            try
            {
                byte[]? audioBytes = File.ReadAllBytes(path);

                if (audioBytes == null || audioBytes.Length == 0)
                {
                    Logger.Warn($"Audio file is empty: {path}");
                    return;
                }

                // Get file extension for format reference
                string ext = Path.GetExtension(path);
                PlayAudio(audioBytes, ext);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Failed to read audio file '{path}'");
            }
        }

        private void PlayAudio(byte[] audioBytes, string fileExtension)
        {
            MultiDevicePlayer? player = _ServiceRegistry.GetMultiDevicePlayer();

            if (player == null)
            {
                Logger.Warn("MultiDevicePlayer not available");
                return;
            }

            if (audioBytes == null || audioBytes.Length == 0)
            {
                Logger.Warn("Audio bytes are null or empty");
                return;
            }

            try
            {
                List<AudioChannelSettings> outputDevices = player.GetSelectedDevices();

                if (outputDevices.Count == 0)
                {
                    Logger.Debug("No output devices selected for playback");
                    return;
                }

                // MultiDevicePlayer now handles WAV/MP3/OGG decoding via AudioDecoder
                player.Play(audioBytes, outputDevices);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Failed to play audio using MultiDevicePlayer");
            }
        }
    }
}

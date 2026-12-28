using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NLog;
using System.IO;
using Tailgrab.Clients.Audio;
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
        private static readonly Logger _Logger = LogManager.GetCurrentClassLogger();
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

            // 1. Initialize the enumerator and your listener implementation
            var notifications = _enumerator.CreateNotificationClient(useSynchronizationContext: true);
            notifications.DefaultDeviceChanged += (s, e) =>
            {
                // e.DataFlow  – Render (output) or Capture (input)
                // e.Role      – Multimedia, Communications, or Console
                // e.DeviceId  – the new default device ID (can be null if none available)
                _Logger.Info($"Default {e.Flow} device changed to: {e.DeviceId}");
                MMDeviceEnumerator _enumerator = new();
                var device = _enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active)
                    .FirstOrDefault(d => d.ID.Contains(e.DeviceId, StringComparison.OrdinalIgnoreCase));
                _Logger.Info($"As Device {device?.ID} named : {device?.FriendlyName}");

                if (device != null && device.DataFlow == DataFlow.Render)
                {
                    RaiseOutputDeviceChanged(device.FriendlyName);
                }
            };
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
                _Logger.Warn(ex, "Failed to enumerate sounds directory");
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

            string? filePath = name;

            // System sounds
            switch (name.Trim().ToLowerInvariant())
            {
                case "asterisk":
                    filePath = GetSystemSoundPath("SystemAsterisk");
                    break;
                case "beep":
                    filePath = GetSystemSoundPath(".Default");
                    break;
                case "exclamation":
                case "warning":
                    filePath = GetSystemSoundPath("SystemExclamation");
                    break;
                case "hand":
                case "error":
                    filePath = GetSystemSoundPath("SystemHand");
                    break;
                case "question":
                    filePath = GetSystemSoundPath("SystemQuestion");
                    break;
                default:
                    // Treat as filename under ./sounds
                    filePath = GetApplicationSoundPath(name);
                    break;
            }

            if (string.IsNullOrWhiteSpace(filePath))
            { 
                _Logger.Warn($"No sound assigned for the requested system sound or file not found. '{filePath}'");
                return; 
            }

            // Treat as filename under ./sounds
            PlaySoundFromPath(filePath);
        }

        private string? GetSystemSoundPath(string eventName)
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                $@"AppEvents\Schemes\Apps\.Default\{eventName}\.Current");

            var value = key?.GetValue(
                "",
                null,
                RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

            if (string.IsNullOrWhiteSpace(value))
                return null; // No sound assigned.

            var path = Environment.ExpandEnvironmentVariables(value);

            return File.Exists(path) ? path : null;
        }

        private string? GetApplicationSoundPath(string soundFileName)
        {
            var soundsDir = Path.Combine(CommonConst.APPLICATION_LOCAL_DATA_PATH, "sounds");
            // search for file with supported extensions
            var exts = new[] { ".wav", ".mp3", ".ogg" };
            foreach (var ext in exts)
            {
                var path = Path.Combine(soundsDir, soundFileName + ext);
                if (File.Exists(path))
                {
                    return path;
                }
            }

            // also allow candidate to already include extension inside sounds dir
            var direct = Path.Combine(soundsDir, soundFileName);
            if (File.Exists(direct))
            {
                return direct;
            }

            return null;
        }

        private void PlaySoundFromPath(string soundFilePath)
        {
            if (!EnableSounds) return;

            _Logger.Debug($"PlaySoundFromPath: {soundFilePath}");

            try
            {
                // If an absolute or relative path was passed, respect it
                if (Path.IsPathRooted(soundFilePath))
                {
                    if (File.Exists(soundFilePath))
                    {
                        PlayFile(soundFilePath);
                        return;
                    }
                }

                _Logger.Warn($"Sound file not found: {soundFilePath}");
            }
            catch (Exception ex)
            {
                _Logger.Warn(ex, $"Failed to play sound '{soundFilePath}'");
            }
        }


        private void PlayFile(string path)
        {
            if (!File.Exists(path))
            {
                _Logger.Warn($"Audio file not found: {path}");
                return;
            }

            _Logger.Debug($"PlayFile: {path}");

            try
            {
                byte[]? audioBytes = File.ReadAllBytes(path);

                if (audioBytes == null || audioBytes.Length == 0)
                {
                    _Logger.Warn($"Audio file is empty: {path}");
                    return;
                }

                // Get file extension for format reference
                string ext = Path.GetExtension(path);
                PlayAudio(audioBytes, ext);
            }
            catch (Exception ex)
            {
                _Logger.Warn(ex, $"Failed to read audio file '{path}'");
            }
        }

        private void PlayAudio(byte[] audioBytes, string fileExtension)
        {

            if (audioBytes == null || audioBytes.Length == 0)
            {
                _Logger.Warn("Audio bytes are null or empty");
                return;
            }

            try
            {
                List<AudioChannelSettings> outputDevices = GetSelectedDevices();

                if (outputDevices.Count == 0)
                {
                    _Logger.Debug("No output devices selected for playback");
                    return;
                }

                foreach (var device in outputDevices)
                {
                    _Logger.Debug($"PlayAudio on device: {device.DeviceName} (ID: {device.Volume})");
                }

                // MultiDevicePlayer now handles WAV/MP3/OGG decoding via AudioDecoder
                Play(audioBytes, outputDevices);
            }
            catch (Exception ex)
            {
                _Logger.Warn(ex, $"Failed to play audio using MultiDevicePlayer");
            }
        }

        #region Play Audio to multiple output devices
        public event EventHandler<OutputDeviceChangedEventArgs>? OutputDeviceChanged;
        private readonly List<IWavePlayer> _players = new();
        private readonly List<IWaveProvider> _readers = new();
        private static readonly MMDeviceEnumerator _enumerator = new();

        // Queue-based playback support
        private readonly Queue<(byte[] audioBytes, List<AudioChannelSettings> devices)> _playbackQueue = new();
        private readonly object _queueLock = new();
        private bool _isPlayingQueuedItem = false;
        private CancellationTokenSource? _queueCancellation;
        private Task? _queueProcessorTask;
        private TaskCompletionSource<bool>? _playbackCompleteSource;

        #region Audio Channel Settings
        private Dictionary<string, AudioChannelSettings> _deviceSettings = new Dictionary<string, AudioChannelSettings>();

        public void SetChannelSettings(int channel, string deviceName, float volume, bool isMuted)
        {
            string deviceKey = $"Channel{channel}";
            _deviceSettings[deviceKey] = new AudioChannelSettings(deviceName, volume, isMuted);
            _Logger.Debug($"Set settings for {deviceKey}: Device={deviceName}, Volume={volume}, IsMuted={isMuted}");
        }

        public AudioChannelSettings? GetChannelSettings(int channel)
        {
            string deviceKey = $"Channel{channel}";
            if (_deviceSettings.TryGetValue(deviceKey, out var settings))
            {
                _Logger.Debug($"Retrieved settings for {deviceKey}: Device={settings.DeviceName}, Volume={settings.Volume}, IsMuted={settings.IsMuted}");
                return settings;
            } 
            else
            {
                _Logger.Debug($"No settings found for {deviceKey}; Default settings will be used.");
                _deviceSettings[deviceKey] = new AudioChannelSettings("None", 0.25f, true);
                return _deviceSettings[deviceKey];
            }
        }

        #endregion

        public bool IsMuteAudio { get; set; } = false;

        public float Volume1 { get; set; } = 1.0f;

        private void RaiseOutputDeviceChanged(string deviceFriendlyName)
        {
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
                    OutputDeviceChanged?.Invoke(this, new OutputDeviceChangedEventArgs(deviceFriendlyName))
                );
            }
            else
            {
                OutputDeviceChanged?.Invoke(this, new OutputDeviceChangedEventArgs(deviceFriendlyName));
            }
        }


        #region Play Audio to select devices
        /// <summary>
        /// Plays decoded audio (WAV, MP3, OGG) to multiple output devices simultaneously.
        /// Queues the playback if another playback is already in progress.
        /// Next queued playback starts 500ms after the previous one completes on all devices.
        /// </summary>
        public void Play(byte[] audioBytes, params List<AudioChannelSettings> deviceNames)
        {
            if (audioBytes == null || audioBytes.Length == 0)
            {
                _Logger.Warn("Audio bytes are null or empty");
                return;
            }

            lock (_queueLock)
            {
                _playbackQueue.Enqueue((audioBytes, deviceNames));
                _Logger.Debug($"Queued playback. Queue size: {_playbackQueue.Count}");

                if (!_isPlayingQueuedItem)
                {
                    _isPlayingQueuedItem = true;
                    _queueCancellation = new CancellationTokenSource();
                    _queueProcessorTask = ProcessQueueAsync(_queueCancellation.Token);
                }
            }
        }

        private async Task ProcessQueueAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    (byte[] audioBytes, List<AudioChannelSettings> devices)? item = null;

                    lock (_queueLock)
                    {
                        if (_playbackQueue.Count > 0)
                        {
                            item = _playbackQueue.Dequeue();
                        }
                        else
                        {
                            _isPlayingQueuedItem = false;
                            break;
                        }
                    }

                    if (item != null)
                    {
                        _Logger.Debug($"Processing queued playback. Remaining in queue: {_playbackQueue.Count}");

                        Stop(); // Stop any previous playback

                        try
                        {
                            PlayInternal(item.Value.audioBytes, item.Value.devices);

                            // Wait for all playback to complete
                            await WaitForPlaybackCompleteAsync(cancellationToken).ConfigureAwait(false);

                            _Logger.Debug("Playback complete, waiting 1000ms before next item");

                            // 1000ms pause before starting next item
                            await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            _Logger.Debug("Queue processing cancelled");
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _Logger.Error($"Error in queue processor: {ex.Message}");
            }
            finally
            {
                lock (_queueLock)
                {
                    _isPlayingQueuedItem = false;
                }
            }
        }

        private async Task WaitForPlaybackCompleteAsync(CancellationToken cancellationToken)
        {
            lock (_players)
            {
                if (_players.Count == 0)
                {
                    return; // Nothing to wait for
                }

                _playbackCompleteSource = new TaskCompletionSource<bool>();
            }

            try
            {
                // Wait for all players to finish, with a timeout safety net
                var completionTask = _playbackCompleteSource!.Task;
                var timeoutTask = Task.Delay(Timeout.Infinite, cancellationToken);
                await Task.WhenAny(completionTask, timeoutTask).ConfigureAwait(false);

                // Add extra buffer time to allow WASAPI device buffers to fully drain
                await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            finally
            {
                lock (_players)
                {
                    _playbackCompleteSource = null;
                }
            }
        }

        private void PlayInternal(byte[] audioBytes, List<AudioChannelSettings> deviceNames)
        {
            if (audioBytes == null || audioBytes.Length == 0)
            {
                _Logger.Warn("Audio bytes are null or empty");
                return;
            }

            _Logger.Debug($"Starting playback to {deviceNames.Count()} devices.");

            foreach (AudioChannelSettings item in deviceNames)
            {
                _Logger.Debug($"Attempting to play to device: {item.DeviceName} with volume: {item.Volume}, IsMuted: {item.IsMuted}");

                if (item.IsMuted)
                {
                    _Logger.Debug($"Skipping muted device: {item.DeviceName}");
                    continue;
                }

                try
                {
                    // Find the render device by friendly name
                    var device = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)
                        .FirstOrDefault(d => d.FriendlyName.Contains(item.DeviceName, StringComparison.OrdinalIgnoreCase));

                    if (device == null)
                    {
                        _Logger.Warn($"Render device not found: {item.DeviceName}");
                        continue;
                    }

                    // Decode audio to get proper wave format (auto-detects WAV/MP3/OGG and handles metadata)
                    IWaveProvider? decodedReader = AudioDecoder.DecodeAudio(audioBytes);

                    if (decodedReader == null)
                    {
                        _Logger.Warn($"Failed to decode audio");
                        continue;
                    }

                    var player = new WasapiPlayerBuilder()
                        .WithDevice(device)
                        .WithLatency(200)
                        .WithSharedMode()
                        .WithEventSync()
                        .Build();

                    player.Init(decodedReader);
                    player.Volume = item.Volume;
                    player.Play();
                    _Logger.Debug($"Playing audio to device: {item.DeviceName} with volume: {item.Volume}");

                    _players.Add(player);
                    _readers.Add(decodedReader);

                    // Cleanup when playback stops
                    _ = MonitorPlaybackAsync(player, decodedReader, item.DeviceName);
                }
                catch (Exception ex)
                {
                    _Logger.Error($"Error playing audio to device {item.DeviceName}: {ex.Message}");
                    continue;
                }
            }
        }

        private async Task MonitorPlaybackAsync(IWavePlayer player, IWaveProvider reader, string deviceName)
        {
            try
            {
                while (player.PlaybackState == PlaybackState.Playing)
                {
                    await Task.Delay(100).ConfigureAwait(false);
                }

                // Playback stopped or failed, clean up
                _Logger.Debug($"Playback finished for device: {deviceName}. Cleaning up resources.");
                RemovePlayer(player, reader);

                // Check if all players have finished
                lock (_players)
                {
                    if (_players.Count == 0 && _playbackCompleteSource != null)
                    {
                        _playbackCompleteSource.TrySetResult(true);
                    }
                }
            }
            catch (Exception ex)
            {
                _Logger.Error($"Error monitoring playback for {deviceName}: {ex.Message}");
                RemovePlayer(player, reader);

                lock (_players)
                {
                    if (_players.Count == 0 && _playbackCompleteSource != null)
                    {
                        _playbackCompleteSource.TrySetResult(true);
                    }
                }
            }
        }

        private void RemovePlayer(IWavePlayer player, IWaveProvider reader)
        {
            lock (_players) // Thread-safe removal
            {
                _players.Remove(player);
                _readers.Remove(reader);
                player?.Dispose();
                (reader as IDisposable)?.Dispose();
            }
        }

        public List<AudioChannelSettings> GetSelectedDevices()
        {
            List<AudioChannelSettings> devices = new List<AudioChannelSettings>();
            foreach (AudioChannelSettings settings in _deviceSettings.Values)
            {
                if (settings.IsMuted == false)
                {
                    devices.Add(settings);
                }
            }

            return devices;
        }

        public void Stop()
        {
            lock (_queueLock)
            {
                _queueCancellation?.Cancel();
                _playbackQueue.Clear();
                _isPlayingQueuedItem = false;
            }

            lock (_players)
            {
                foreach (var p in _players) { p.Stop(); p.Dispose(); }
                foreach (var r in _readers) { (r as IDisposable)?.Dispose(); }
                _players.Clear();
                _readers.Clear();
            }
        }

        public void Dispose() => Stop();

        public List<string> GetAvailableOutputDevices()
        {
            var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            return devices.Select(d => d.FriendlyName).ToList();
        }
        public string GetDefaultOutputDevice()
        {
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console).FriendlyName;
        }

        public List<string> GetAvailableInputDevices()
        {
            var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            return devices.Select(d => d.FriendlyName).ToList();
        }

        public string GetDefaultInputDevice()
        {
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console).FriendlyName;
        }

        #endregion
        #endregion
    }

    public class OutputDeviceChangedEventArgs : EventArgs
    {
        public string DeviceFriendlyName { get; }

        public OutputDeviceChangedEventArgs(string deviceFriendlyName)
        {
            DeviceFriendlyName = deviceFriendlyName;
        }
    }


    #region Channel Item Settings
    public class AudioChannelSettings
    {
        public AudioChannelSettings(string deviceName, float volume = 0.75f, bool isMuted = false)
        {
            DeviceName = deviceName;
            Volume = volume;
            IsMuted = isMuted;
        }

        public string DeviceName { get; init; }
        public float Volume { get; init; }
        public bool IsMuted { get; init; }

        public override string ToString()
        {
            return $"Device: {DeviceName}, Volume: {Volume}, IsMuted: {IsMuted}";
        }
    }
    #endregion

}

using NLog;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Net.Http;
using Tailgrab.Clients.OSC;
using Tailgrab.Common;
using Tailgrab.Manager;


namespace Tailgrab.Actions
{
    public interface IAction
    {
        void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry);
    }

    public static class ActionDataFormater
    {
        static Logger logger = LogManager.GetCurrentClassLogger();

        public static string FormatData(string text, Dictionary<string, string> actionData)
        {      
            logger.Debug($"Formatting data for text: '{text}' with actionData: {string.Join(", ", actionData.Select(kvp => $"{kvp.Key}={kvp.Value}"))}");
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }
            foreach (var kvp in actionData)
            {
                text = text.Replace($"{{{kvp.Key}}}", kvp.Value);
            }
            return text;
        }
    }

    public class DelayAction : IAction
    {
        public int DelayMilliseconds { get; set; }
        public Logger logger = LogManager.GetCurrentClassLogger();

        public DelayAction(int delayMilliseconds)
        {
            DelayMilliseconds = delayMilliseconds;
            logger.Warn($"Added DelayAction: Will delay for : '{DelayMilliseconds}' milliseconds.");

        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            if (DelayMilliseconds <= 0)
            {
                return;
            }

            Thread.Sleep(DelayMilliseconds);
        }

        public override string ToString()
        {
            return $"DelayAction: Delay for : '{DelayMilliseconds}' milliseconds.";
        }
    }


    public class KeystrokesAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public string WindowTitle { get; set; }
        public string Keys { get; set; }

        public KeystrokesAction(string windowTitle, string keys)
        {
            WindowTitle = windowTitle;
            Keys = keys;

            logger.Info($"Added KeystrokesAction: Window Title: '{WindowTitle}' with Keys: {Keys}.");
        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            if (WindowTitle == null || Keys == null)
            {
                logger.Info($"KeystrokesAction: Window Title: '{WindowTitle}' or Keys: {Keys} not supplied.");
                return;
            }

            try
            {
                var procs = Process.GetProcessesByName(WindowTitle);
                if (procs == null || procs.Length == 0)
                {
                    logger.Info($"KeystrokesAction: Process: '{WindowTitle}' not found.");
                    return;
                }

                var proc = procs[0];
                IntPtr hWnd = proc.MainWindowHandle;
                if (hWnd == IntPtr.Zero)
                {
                    hWnd = FindMainWindowHandleForProcess(proc.Id);
                }

                if (hWnd == IntPtr.Zero)
                {
                    logger.Info($"KeystrokesAction: Process: '{WindowTitle}' Could not find a main window for the process.");
                    return;
                }

                if (!BringWindowToForeground(hWnd))
                {
                    logger.Info($"KeystrokesAction: Process: '{WindowTitle}' Could not bring the window to the foreground.");
                    return;
                }

                // Give the system a moment to focus the window
                Thread.Sleep(500);


                // Use SendInput with unicode characters for reliable keystroke delivery
                System.Windows.Forms.SendKeys.SendWait(ActionDataFormater.FormatData(Keys, content));
            }
            catch (Exception ex)
            {
                logger.Error(ex, "KeystrokesAction: Error while attempting to find target process/window");
            }
        }

        private static IntPtr FindMainWindowHandleForProcess(int pid)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd))
                    return true;

                GetWindowThreadProcessId(hWnd, out uint windowPid);
                if ((int)windowPid != pid)
                    return true;

                int length = GetWindowTextLength(hWnd);
                if (length == 0)
                    return true;

                // first visible window with text for the process
                found = hWnd;
                return false; // stop enumeration
            }, IntPtr.Zero);

            return found;
        }

        private static bool BringWindowToForeground(IntPtr hWnd)
        {
            const int SW_RESTORE = 9;

            if (IsIconic(hWnd))
            {
                ShowWindow(hWnd, SW_RESTORE);
            }

            IntPtr foreground = GetForegroundWindow();
            uint foregroundThread = GetWindowThreadProcessId(foreground, out _);
            uint targetThread = GetWindowThreadProcessId(hWnd, out _);
            uint currentThread = GetCurrentThreadId();

            // Attach input threads so SetForegroundWindow works reliably
            bool attached = false;
            if (currentThread != targetThread)
            {
                attached = AttachThreadInput(currentThread, targetThread, true);
            }

            bool result = SetForegroundWindow(hWnd);
            BringWindowToTop(hWnd);
            SetFocus(hWnd);

            if (attached)
            {
                AttachThreadInput(currentThread, targetThread, false);
            }

            return result;
        }

        public override string ToString()
        {
            return $"KeystrokesAction: Window Title: '{WindowTitle}' with Keys: {Keys}.";
        }

        #region PInvoke

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr SetFocus(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public int type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            // we only need keyboard input for this use
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        #endregion
    }


    public class OSCAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public string ParameterName { get; set; }

        public VRChatOSCTypeEnum OscTypeValue { get; set; }

        public string Value { get; set; }

        public ServiceRegistry? LocalSvcRegistry { get; set; }

        public OSCAction(string parameterName, VRChatOSCTypeEnum type, string value)
        {
            ParameterName = parameterName;
            OscTypeValue = type;
            Value = value;

            logger.Info($"Added OSCAction: Parameter: '{ParameterName}'; Type: {OscTypeValue}; Value: {Value}.");

        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {

            if (LocalSvcRegistry == null)
            {
                logger.Error("OSCAction: LocalSvcRegistry is null. Cannot perform OSC action.");
                return;
            }
            
            VRChatOSCChatbox chatbox = LocalSvcRegistry.GetVRChatOSCChatbox();

            var parameterName = ParameterName;
            var value = Value;


            if (string.IsNullOrEmpty(parameterName) || string.IsNullOrEmpty(value))
            {
                return;
            }


            switch (OscTypeValue)
            {
                case VRChatOSCTypeEnum.b:
                    if (bool.TryParse(value, out bool boolValue))
                    {
                        chatbox.SendValue(parameterName, boolValue);
                    }
                    break;
                case VRChatOSCTypeEnum.i:
                    if (int.TryParse(value, out int intValue))
                    {
                        chatbox.SendValue(parameterName, intValue);
                    }
                    break;
                case VRChatOSCTypeEnum.f:
                    if (float.TryParse(value, out float floatValue))
                    {
                        chatbox.SendValue(parameterName, floatValue);
                    }
                    break;
                default:
                    string text = ActionDataFormater.FormatData(value, content);
                    if (parameterName.StartsWith("/chatbox/input"))
                    {
                        chatbox.SendMessage(text);
                    } else
                    {
                        chatbox.SendValue(parameterName, text);
                    }
                    break;
            }
        }

        public override string ToString()
        {
            return $"OSCAction: Parameter: '{ParameterName}'; Type: {OscTypeValue}; Value: {Value}.";
        }   
    }

    public class TTSAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public int Volume { get; set; } = 100;

        public int Rate { get; set; } = 0;

        public string Text { get; set; }

        public ServiceRegistry? LocalSvcRegistry { get; set; }

        public TTSAction(string text, int volume, int rate)
        {
            Text = text;
            Volume = volume;
            Rate = rate;

            logger.Info($"Added TTSAction: Parameter: '{Text}'; Volume: {Volume}; Rate: {Rate}.");

        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            if (string.IsNullOrEmpty(Text))
            {
                return;
            }

            if(LocalSvcRegistry == null)
            {
                logger.Error("TTSAction: LocalSvcRegistry is null. Cannot perform TTS action.");
                return;
            }

            string textToSpeak = ActionDataFormater.FormatData(Text, content);
            LocalSvcRegistry.SendTTSEvent(textToSpeak);
        }

        public override string ToString()
        {
            return $"TTSAction: Parameter: '{Text}'; Volume: {Volume}; Rate: {Rate}.";
        }
    }

    public class PlaySoundAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public string soundFile { get; set; }

        public PlaySoundAction(string soundFile)
        {
            this.soundFile = soundFile;

            logger.Info($"Added PlaySoundAction: SoundFile: '{soundFile}'.");
        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            var soundFile = this.soundFile;
            if (string.IsNullOrEmpty(soundFile))
            {
                return;
            }

            // Play the sound file
            // (Implementation depends on the audio library you are using)
            logger.Info($"PlaySoundAction: Playing SoundFile: '{soundFile}'.");
            SoundManager? soundManager = serviceRegistry.GetSoundManager();
            soundManager?.PlaySound(soundFile);
        }

        public override string ToString()
        {
            return $"PlaySoundAction: SoundFile: '{soundFile}'.";
        }
    }

    public class HTTPGetAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public string Url { get; set; }
        public string? Cookies { get; set; }
        public int Timeout { get; set; }

        private static readonly HttpClient _httpClient = new HttpClient();

        public HTTPGetAction(string url, string? cookies, int timeout)
        {
            Url = url;
            Cookies = cookies;
            Timeout = timeout;

            logger.Info($"Added HTTPGetAction: Url: '{url}'; Timeout: {timeout}.");
        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            var url = this.Url;
            if (string.IsNullOrEmpty(url))
            {
                return;
            }

            string formatedUri = Uri.EscapeDataString(ActionDataFormater.FormatData(url, content));
            logger.Info($"HTTPGetAction: Performing GET request to URL: '{formatedUri}'.");

            // Perform the HTTP GET request
            _httpClient.Timeout = TimeSpan.FromMilliseconds(Timeout);
            _httpClient.DefaultRequestHeaders.Clear();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "TailGrabClient/1.0");
            _httpClient.DefaultRequestHeaders.Add("Accept", "*/*");
            _httpClient.DefaultRequestHeaders.Add("Connection", "keep-alive");
            _httpClient.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, deflate, br");
            if (!string.IsNullOrEmpty(Cookies))
            {
               _httpClient.DefaultRequestHeaders.Add("Cookie", Cookies);
            }
            Task.Run(() => _httpClient.GetAsync(formatedUri).ContinueWith(responseTask =>
            {
                if (responseTask.IsCompletedSuccessfully)
                {
                    var response = responseTask.Result;
                    logger.Info($"HTTPGetAction: Received response with status code: {response.StatusCode} for URL: '{formatedUri}'.");
                }
                else
                {
                    logger.Error(responseTask.Exception, $"HTTPGetAction: Error performing GET request to URL: '{formatedUri}'.");
                }
            }));
        }

        public override string ToString()
        {
            return $"HTTPGetAction: Url: '{Url}'; Timeout: {Timeout}.";
        }
    }

    public class HTTPPostAction : IAction
    {
        public Logger logger = LogManager.GetCurrentClassLogger();

        public string Url { get; set; }
        public string? Cookies { get; set; }
        public int Timeout { get; set; }

        private static readonly HttpClient _httpClient = new HttpClient();

        public HTTPPostAction(string url, string? cookies, int timeout)
        {
            Url = url;
            Cookies = cookies;
            Timeout = timeout;

            logger.Info($"Added HTTPPostAction: Url: '{url}'; Timeout: {timeout}.");
        }

        public void PerformAction(Dictionary<string, string> content, ServiceRegistry serviceRegistry)
        {
            var url = this.Url;
            if (string.IsNullOrEmpty(url))
            {
                return;
            }

            string formatedUri = Uri.EscapeDataString( ActionDataFormater.FormatData(url, content));
            logger.Info($"HTTPPostAction: Performing POST request to URL: '{formatedUri}'.");

            // Perform the HTTP POST request
            _httpClient.Timeout = TimeSpan.FromMilliseconds(Timeout);
            _httpClient.DefaultRequestHeaders.Clear();
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "TailGrabClient/1.0");
            _httpClient.DefaultRequestHeaders.Add("Accept", "*/*");
            _httpClient.DefaultRequestHeaders.Add("Connection", "keep-alive");
            _httpClient.DefaultRequestHeaders.Add("Accept-Encoding", "gzip, deflate, br");
            if (!string.IsNullOrEmpty(Cookies))
            {
                _httpClient.DefaultRequestHeaders.Add("Cookie", Cookies);
            }
            Task.Run(() => _httpClient.PostAsync(formatedUri, new FormUrlEncodedContent(content)).ContinueWith(responseTask =>
            {
                if (responseTask.IsCompletedSuccessfully)
                {
                    var response = responseTask.Result;
                    logger.Info($"HTTPPostAction: Received response with status code: {response.StatusCode} for URL: '{formatedUri}'.");
                }
                else
                {
                    logger.Error(responseTask.Exception, $"HTTPPostAction: Error performing POST request to URL: '{formatedUri}'.");
                }
            }));
        }

        public override string ToString()
        {
            return $"HTTPPostAction: Url: '{Url}'; Timeout: {Timeout}.";
        }
    }
}

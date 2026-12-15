using System.Text.RegularExpressions;
using Tailgrab.Clients.XSOverlay;

namespace Tailgrab.LineHandler
{
    public class QuitHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\WVRCApplication: HandleApplicationQuit at ([\d\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_TOTALSEC = 3;


        public QuitHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** VRC Quit Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string totalTime = m.Groups[VRC_TOTALSEC].Value;

                // Create a TimeSpan object from the total number of seconds
                TimeSpan time = TimeSpan.FromSeconds(Double.Parse(totalTime));

                TextToLog(LogLevel.Info, $"Application Stop :  {time}", true, COLOR_PREFIX);

                _serviceRegistry.Notify(new Tailgrab.Events.VRChat.QuitEvent(LogOutput));

                OverlayManager overlay = _serviceRegistry.GetXSOverlay();
                overlay.Dispose();


                Dictionary<string, string> actionData = new Dictionary<string, string>
                {
                    { "action", "quit" },
                    { "timestamp", timestamp },
                    { "totalTime", totalTime }
                };

                ExecuteActions(actionData);
                return true;
            }
            return false;
        }
    }
}

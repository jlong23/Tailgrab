using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using static Tailgrab.Clients.VRChat.VRChatClient;

namespace Tailgrab.LineHandler
{

    public class LIFTUPHandler : AbstractLineHandler
    {
        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Error[\W]{6})-\W\W\[LIFTUP\]\WERROR\: Couldn't find the player that left";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;


        public LIFTUPHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** LIFTUP Error Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;

                _serviceRegistry.Notify(new LiftupErrorEvent(LogOutput));

                string userId = _serviceRegistry.GetPlayerManager().LastPlayerLeaveEventUserId;
                VRChatUserProfileEntry? userProfileEntry = Task.Run(() => _serviceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(userId)).Result;

                TextToLog(LogLevel.Warn, $"LIFTUPHandler: Could not find user profile entry for the player that left.", true, COLOR_PREFIX);

                Dictionary<string, string> actionData = new Dictionary<string, string>
                {
                    { "timestamp", timestamp },
                    { "userName", userProfileEntry?.DisplayName ?? "Unknown" },
                    { "userId", userProfileEntry?.UserId ?? "Unknown" }
                };
                ExecuteActions(actionData);

                return true;
            }
            return false;
        }
    }
}
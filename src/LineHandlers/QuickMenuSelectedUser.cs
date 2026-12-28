using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{
    public class QuickMenuSelectedUser : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Warning[\W]{4})-\W\WVP QuickMenuSelectedUserV2 AboutToNavigate\(\) QuickMenuSelectedUserV2\?id=([\S\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_USERID = 3;


        public QuickMenuSelectedUser(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** QuickMenuSelectedUser Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string userId = m.Groups[VRC_USERID].Value;
                TextToLog(LogLevel.Info, $"UserSelected : {userId}", true, COLOR_PREFIX);

                Player? player = PlayerManager.GetPlayerByUserId(userId);
                if(player != null)
                {
                    _serviceRegistry.Notify(new PlayerSelectedEvent(player.UserId, player.DisplayName));

                    Dictionary<string, string> actionData = new Dictionary<string, string>
                    {
                        { "timestamp", timestamp },
                        { "userId", userId },
                        { "userName", player?.DisplayName ?? string.Empty  },
                    };

                    ExecuteActions(actionData);
                }

                return true;
            }
            return false;
        }
    }
}
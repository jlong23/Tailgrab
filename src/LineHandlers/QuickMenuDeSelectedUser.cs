using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{

    public class QuickMenuDeSelectedUser : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Warning[\W]{4})-\W\WVP QuickMenuSelectedUser Finish\(\)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;


        public QuickMenuDeSelectedUser(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** QuickMenuDeSelectedUser Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;

                Player? player = PlayerManager.GetSelectedUser();
                if(player != null)
                {
                    _serviceRegistry.Notify(new PlayerDeselectedEvent(player.UserId, player.DisplayName));

                    PlayerManager.ClearSelectedUser();
                    TextToLog(LogLevel.Info, $"UserDeSelected : {player?.UserId ?? string.Empty}", true, COLOR_PREFIX);

                    Dictionary<string, string> actionData = new Dictionary<string, string>
                    {
                        { "timestamp", timestamp },
                        { "userId", player?.UserId ?? string.Empty },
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
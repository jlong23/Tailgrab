using System.Text.RegularExpressions;
using Tailgrab.Common;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{
    public class WarnKickHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[ModerationManager\]\W([\S\W]+)\Whas\Wbeen\W(warned|kicked)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_DISPLAYNAME = 3;
        public static readonly int VRC_ACTION = 4;


        public WarnKickHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** Moderation Warn/Kick Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string userName = m.Groups[VRC_DISPLAYNAME].Value;
                string action = m.Groups[VRC_ACTION].Value;
                TextToLog(LogLevel.Info, $"User Moderation : {userName} to {action}", true, COLOR_PREFIX);

                _serviceRegistry.Notify(new PlayerGroupModerationEvent(userName, action));

                Player? player = PlayerManager.GetPlayerByDisplayName(userName);
                Dictionary<string, string> actionData = new Dictionary<string, string>
                {
                    { "timestamp", timestamp },
                    { "userName", userName },
                    { "action", action },
                    { "userId", player?.UserId.ToString() ?? string.Empty  },
                    { "trustLevel", TrustClassEnumMapper.MapEnumToDescription( player?.UserTrustClass ?? TrustClassEnum.VISITOR ) },
                    { "avatarId", player?.AvatarId.ToString() ?? string.Empty },
                    { "avatarName", player?.AvatarName ?? string.Empty },
                    { "elapsedMinutes", player?.InstanceStartTime != null ? (DateTime.Now - player.InstanceStartTime).ToString("hh\\:mm") : string.Empty },
                };

                ExecuteActions(actionData);
                return true;
            }
            return false;
        }
    }
}


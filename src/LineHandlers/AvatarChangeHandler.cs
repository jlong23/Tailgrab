using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{

    public class AvatarChangeHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[Behaviour\]\WSwitching\W([\S\W]+)\Wto\Wavatar\W([\S\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_DISPLAYNAME = 3;
        public static readonly int VRC_AVATARNAME = 4;


        public AvatarChangeHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** AvatarChange Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string userName = m.Groups[VRC_DISPLAYNAME].Value;
                string avatarName = m.Groups[VRC_AVATARNAME].Value;

                TextToLog(LogLevel.Info, $"Avatar Change : {userName} to {avatarName}", true, COLOR_PREFIX);

                _serviceRegistry.Notify(new PlayerAvatarChangeEvent(userName, avatarName));

                Player? player = PlayerManager.GetPlayerByDisplayName(userName);

                Dictionary<string, string> actionData = new Dictionary<string, string>
                {
                    { "timestamp", timestamp },
                    { "userName", userName },
                    { "userId", player?.UserId.ToString() ?? string.Empty },
                    { "avatarName", avatarName }
                };

                ExecuteActions(actionData);
                return true;
            }
            return false;
        }
    }
}
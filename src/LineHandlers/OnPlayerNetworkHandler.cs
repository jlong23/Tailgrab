using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{

    // <summary>
    // Handles lines that indicate a player has been assigned a network ID. (Furry Hideout Pensystem)
    // </summary>
    public class OnPlayerNetworkHandler : AbstractLineHandler
    {
        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[NetworkProcessing\]\WTransferring ownership of\WPenManager\W\([\d]+\) to ([^']+).";
        public static readonly string LOG_PATTERN_B = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[NetworkProcessing\]\WTransferred ownership of\WPenManager\W\([\d]+\) to ([\d]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_DISPLAYNAME = 3;
        public static readonly int VRC_NETWORKID = 3;
        
        private string LineADisplayName = string.Empty;

        public OnPlayerNetworkHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** OnPlayer Network ID Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            // A Line Match
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string userName = m.Groups[VRC_DISPLAYNAME].Value;

                LineADisplayName = userName; // Store the display name for potential use in the second pattern

                TextToLog(LogLevel.Info, $"Network ID A Record : {userName}", true, COLOR_PREFIX);
                return true;
            }

            Regex regex_b = new Regex(LOG_PATTERN_B);
            Match mB = regex_b.Match(line);
            if( mB.Success)
            {
                string timestamp = mB.Groups[VRC_DATETIME].Value;
                int networkId = int.Parse(mB.Groups[VRC_NETWORKID].Value);
                
                if( !string.IsNullOrWhiteSpace( LineADisplayName ))
                {
                    // We have a former match from the first pattern, so we can use that display name
                    Player? player = PlayerManager.GetPlayerByDisplayName(LineADisplayName);
                    if(player != null)
                    {
                        string userName = player.DisplayName;

                        TextToLog(LogLevel.Info, $"Network ID B Record : {userName} ({networkId})", true, COLOR_PREFIX);

                        _serviceRegistry.Notify(new PlayerNetworkEvent(userName, networkId));
                        Dictionary<string, string> actionData = new Dictionary<string, string>
                        {
                            { "timestamp", timestamp },
                            { "userName", userName },
                            { "networkId", networkId.ToString() }
                        };

                        ExecuteActions(actionData);
                        LineADisplayName = string.Empty; // Reset after use
                    }

                    return true;
                }
            }

            // We assume the Second Pattern is a continuation of the first pattern, so if we get a match for the second pattern without a prior match for the first pattern, we ignore it.
            LineADisplayName = string.Empty; // Reset after use
            return false;
        }
    }
}


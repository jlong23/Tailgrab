using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using static Tailgrab.Clients.VRChat.VRChatClient;
using VRChat.API.Model;

namespace Tailgrab.LineHandler
{
    public class PropSpawnedHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[VRCItems\]\WItem\W(prop_[\d\w\W]+) spawned by (usr_[\d\w\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_PROPID = 3;
        public static readonly int VRC_USERID = 4;


        public PropSpawnedHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** Prop Spawned Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string propId = m.Groups[VRC_PROPID].Value;
                string userId = m.Groups[VRC_USERID].Value;
                DateTime spawnedAt = DateTime.Parse(timestamp);

                TextToLog(LogLevel.Info, $"Prop Spawned : {propId} by {userId}", true, COLOR_PREFIX);

                PropsResponse? propInfo = Task.Run(() => _serviceRegistry.GetVRChatAPIClient().GetPropById(propId)).Result;
                if(propInfo != null)
                {
                    TextToLog(LogLevel.Info, $"Prop Info: Name: {propInfo.Name}, Author: {propInfo.AuthorName}", true, COLOR_PREFIX);

                    _serviceRegistry.Notify(new PropSpawnedEvent(propId, userId, spawnedAt));

                    Dictionary<string, string> actionData = new Dictionary<string, string>
                    {
                        { "timestamp", timestamp },
                        { "propId", propId },
                        { "propName", propInfo.Name },
                        { "userId", userId },
                        { "propAuthor", propInfo.AuthorName },
                        { "propAuthorId", propInfo.AuthorId },
                        { "propDescription", propInfo.Description }
                    };

                    ExecuteActions(actionData);
                }

                return true;
            }

            return false;
        }
    }
}


using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;

namespace Tailgrab.LineHandler
{
    public class WorldChangeHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[Behaviour\]\WJoining\W(wrld_[0-9a-f\-]+)\:([\S\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_WORLDID = 3;
        public static readonly int VRC_INSTANCEID = 4;


        public WorldChangeHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** World Join Handler: Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string worldId = m.Groups[VRC_WORLDID].Value;
                string instanceId = m.Groups[VRC_INSTANCEID].Value;
                TextToLog(LogLevel.Info, $"World Join : {worldId} as instance {instanceId}", true, COLOR_PREFIX);

                WorldInstanceInfo worldInfo = GetWorldInfo(worldId, instanceId);
                _serviceRegistry.Notify(new WorldChangedEvent(worldInfo, LogOutput));

                Dictionary<string, string> actionData = new Dictionary<string, string>
                {
                    { "timestamp", timestamp },
                    { "worldId", worldId },
                    { "worldName", worldInfo.WorldName },
                    { "instanceId", instanceId },
                    { "userId", worldInfo.UserId },
                    { "userName", worldInfo.UserName },
                    { "privateAccessType", worldInfo.PrivateAccessType },
                    { "groupAccessType", worldInfo.GroupAccessType },
                    { "groupId", worldInfo.GroupId },
                    { "groupName", worldInfo.GroupName },
                    { "region", worldInfo.Region },
                    { "ageGated", worldInfo.AgeGated.ToString() }
                };

                logger.Info(string.Join(", ", actionData.Select(kv => $"{kv.Key}: {kv.Value}")));

                ExecuteActions(actionData);
                return true;
            }
            return false;
        }

        private WorldInstanceInfo GetWorldInfo(string worldId, string instanceId)
        {
            return Task.Run(() => _serviceRegistry.GetPlayerManager().GetWorldInstanceInfo(worldId, instanceId)).Result;
        }
    }
}


namespace Tailgrab.Common
{
    public enum AvatarWatchSourceEnum
    {
        Unknown = 0,
        Gist = 1,
        GlobalBlock = 2,
        Manager = 3,
        Manual = 4,
        Moderation = 5
    }

    public static class AvatarWatchSourceEnumMapper
    {
        public static AvatarWatchSourceEnum MapStringToEnum(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return AvatarWatchSourceEnum.Unknown;
            }

            return value.Trim().ToLowerInvariant() switch
            {
                "gist" => AvatarWatchSourceEnum.Gist,
                "globalblock" => AvatarWatchSourceEnum.GlobalBlock,
                "global_block" => AvatarWatchSourceEnum.GlobalBlock,
                "global block" => AvatarWatchSourceEnum.GlobalBlock,
                "manager" => AvatarWatchSourceEnum.Manager,
                "manual" => AvatarWatchSourceEnum.Manual,
                "moderation" => AvatarWatchSourceEnum.Moderation,
                _ => AvatarWatchSourceEnum.Unknown
            };
        }

        public static string MapEnumToString(AvatarWatchSourceEnum value)
        {
            return value switch
            {
                AvatarWatchSourceEnum.Gist => "Gist",
                AvatarWatchSourceEnum.GlobalBlock => "GlobalBlock",
                AvatarWatchSourceEnum.Manager => "Manager",
                AvatarWatchSourceEnum.Manual => "Manual",
                AvatarWatchSourceEnum.Moderation => "Moderation",
                _ => "Unknown"
            };
        }
    }
}

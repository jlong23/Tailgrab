using System.Text.RegularExpressions;
using Tailgrab.Events.VRChat;
using Tailgrab.PlayerManagement;
using VRChat.API.Model;

namespace Tailgrab.LineHandler
{
    public class EmojiHandler : AbstractLineHandler
    {

        public static readonly string LOG_PATTERN = @"([\d]{4}.[\d]{2}.[\d]{2}\W[\d]{2}:[\d]{2}:[\d]{2})\W(Log[\W]{8}|Debug[\W]{6})-\W\W\[API\]\W\[\d+\]\WSending\WGet\Wrequest\Wto\Whttps://api.vrchat.cloud/api/1/user/(usr_[\d\w\W]+)/inventory/(inv_[\d\w\W]+)";
        public static readonly int VRC_DATETIME = 1;
        public static readonly int VRC_LOGTYPE = 2;
        public static readonly int VRC_USERID = 3;
        public static readonly int VRC_INVENTORYID = 4;


        public EmojiHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
        {
            logger.Info($"** Emoji/Inventory Handler:  Regular Expression: {Pattern}");
        }

        public override bool HandleLine(string line)
        {
            Match m = regex.Match(line);
            if (m.Success)
            {
                string timestamp = m.Groups[VRC_DATETIME].Value;
                string userId = m.Groups[VRC_USERID].Value;
                string inventoryId = m.Groups[VRC_INVENTORYID].Value;
                InventoryItem? item = Task.Run(() => _serviceRegistry.GetVRChatAPIClient()?.GetUserInventoryItem(userId, inventoryId))!.Result;
                if (item != null && ( item.ItemTypeLabel == "Emoji" || item.ItemTypeLabel == "Sticker"))
                {
                    switch (item.ItemTypeLabel)
                    {
                        case "Emoji":
                            _serviceRegistry.Notify(new EmojiSpawnedEvent(userId, inventoryId, item.Name ?? "Unknown Emoji", item.ImageUrl ?? ""));
                            break;
                        case "Sticker":
                            _serviceRegistry.Notify(new StickerSpawnedEvent(userId, inventoryId, item.Name ?? "Unknown Sticker", item.ImageUrl ?? ""));
                            break;
                        default:
                            logger.Warn($"Unknown item type label: {item.ItemTypeLabel} for inventory item: {item.Name}");
                            break; 
                    }

                    TextToLog(LogLevel.Info, $"Emoji/Inventory : {userId} / {inventoryId}", true, COLOR_PREFIX);

                    Player? player = PlayerManager.GetPlayerByUserId(userId);
                    Dictionary<string, string> actionData = new Dictionary<string, string>
                    {
                        { "timestamp", timestamp },
                        { "userId", userId },
                        { "userName", player?.DisplayName ?? string.Empty },
                        { "inventoryId", inventoryId },
                        { "itemName", item.Name ?? "Unknown Item" },
                        { "itemType", item.ItemType.ToString() },
                        { "itemTypeLabel", item.ItemTypeLabel ?? "Unknown Type Label" },
                        { "itemDescription", item.Description ?? "No Description" },
                        { "itemImageUrl", item.ImageUrl ?? "No Image URL" }
                    };

                    ExecuteActions(actionData);
                    return true;
                }
            }

            return false;
        }
    }
}
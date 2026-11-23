using NLog;
using System.Diagnostics.CodeAnalysis;
using Tailgrab.Clients.Ollama;
using Tailgrab.Common;
using Tailgrab.Events.Internal;
using Tailgrab.Events.VRChat;
using Tailgrab.Models;
using Tailgrab.PlayerManagement;
using VRChat.API.Model;
using static Tailgrab.Clients.VRChat.VRChatClient;

namespace Tailgrab.Manager
{
    public class InventoryManager : IObserver<IInternalEvent>, IObserver<IVRChatEvent>
    {
        protected static readonly Logger _Logger = LogManager.GetCurrentClassLogger();
        private static ServiceRegistry? _ServiceRegistry;

        [SetsRequiredMembers]

        public InventoryManager(ServiceRegistry registry)
        {
            if (registry == null) {
                throw new ArgumentNullException(nameof(registry), "ServiceRegistry parameter cannot be null.");
            }
            _ServiceRegistry = registry;
        }

        public static void AddStickerEvent(string displayName, string fileURL)
        {
            Player? player = PlayerManager.GetPlayerByDisplayName(displayName);
            if (player != null)
            {
                player.LastStickerUrl = fileURL;
                PlayerManager.AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.Sticker, $"Spawned sticker: {fileURL}");
                PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }        
        }

        private void OnInventorySpawn(string userId, string inventoryId)
        {
            if (_ServiceRegistry == null)
            {
                _Logger.Warn("ServiceRegistry is not initialized. Cannot fetch inventory item.");
                return;

            }

            InventoryItem? item = null;

            Player? player = PlayerManager.GetPlayerByUserId(userId);
            if (player != null)
            {
                string itemName = "Unknown Item";
                string itemUrl = "";
                string itemContent = "";
                string inventoryType = "Unknown Type";
                string aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.NOT_AVAILABLE);
                try
                {
                    item = Task.Run(() => _ServiceRegistry.GetVRChatAPIClient()?.GetUserInventoryItem(userId, inventoryId))!.Result;
                    if (item != null)
                    {
                        _Logger.Debug($"{item.ToString()}");

                        itemName = item.Name ?? item.ItemType.ToString() ?? "Unknown Item";
                        itemUrl = item.ImageUrl ?? "";
                        itemContent = item.Metadata?.ImageUrl ?? itemUrl;
                        inventoryType = item.ItemTypeLabel ?? "Unknown Type";

                        _Logger.Info($"Fetched inventory item: {itemName} / ({item.ItemTypeLabel}) for user {userId} / URL : {itemUrl}");
                    }
                }
                catch (Exception ex)
                {
                    _Logger.Warn($"Failed to fetch inventory item {inventoryId} / {inventoryType} for user {userId}: {ex.Message}");
                }

                if (inventoryType.Contains("Emoji") || inventoryType.Contains("Sticker"))
                {
                    string evaluatedText = string.Empty;
                    var ollamaClient = _ServiceRegistry.GetOllamaAPIClient();
                    if (ollamaClient != null)
                    {
                        List<string> base64Images = Task.Run(() => _ServiceRegistry.GetVRChatAPIClient().DownloadContentUrls(new List<string> { itemUrl, itemContent }))!.Result ?? new List<string>();

                        ImageReference processItem = new ImageReference
                        {
                            Priority = CommonConst.IMAGE_EVALUATION_PRIORITY_STICKER,
                            InventoryId = inventoryId,
                            UserId = userId,
                            Base64Data = base64Images,
                            ItemName = itemName,
                            ItemContentUrl = itemContent,
                            ItemType = inventoryType
                        };

                        ollamaClient.EnqueueImageEvaluationRequest(processItem);
                    }

                    _ServiceRegistry.GetPlayerManager().UserInventorySpawnPublic(itemUrl, player, inventoryType);
                }
            }
        }


        private void OnWorldChange(WorldInstanceInfo worldInstanceInfo)
        {
            // Clear Cached Data?
        }

        private void OnAIImageEvaluation(ImageReference processItem, ImageEvaluation? evaluated)
        {
            string evaluatedText = string.Empty;
            string aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.NOT_AVAILABLE);
            Player? player = PlayerManager.GetPlayerByUserId(processItem.UserId);

            if (player != null)
            {
                if (evaluated != null)
                {
                    evaluatedText = System.Text.Encoding.UTF8.GetString(evaluated.Evaluation);
                    aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnumMapper.MapEvaluationToEnum(evaluatedText)) ?? AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.INVALID_RESPONSE);
                    _Logger.Info($"Ollama classification for inventory item {processItem.InventoryId}: {aiClassification}: {evaluatedText}");
                    if (!aiClassification.Equals("OK") && !evaluated.IsIgnored)
                    {
                        PlayerManager.AddPlayerEventByUserId(processItem.UserId, PlayerEvent.EventType.Emoji, $"AI Evaluation: Spawned Item {processItem.ItemName} ({processItem.ItemType}) was classified {aiClassification}");
                        player.AddAlertMessage(AlertClassEnum.EmojiSticker, AlertTypeEnum.Nuisance, $"{aiClassification}");
                    }
                }

                PlayerInventory inventory = new(processItem.InventoryId, processItem.ItemName, processItem.ItemContentUrl, processItem.ItemType, aiClassification, evaluatedText);
                player.Inventory.Add(inventory);

                PlayerManager.AddPlayerEventByUserId(processItem.UserId, PlayerEvent.EventType.Emoji, $"Spawned Item: {processItem.ItemName} ({processItem.InventoryId})");
                PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }
        }


        #region IObserver<IVRChatEvent> Implementation
        public void OnNext(IVRChatEvent vrChatEvent)
        {
            switch (vrChatEvent.VRChatEventType)
            {
                case VRChatEventType.EmojiSpawned:
                    EmojiSpawnedEvent emojiSpawnedEvent = (EmojiSpawnedEvent)vrChatEvent;
                    Task.Run(() => OnInventorySpawn(emojiSpawnedEvent.UserId, emojiSpawnedEvent.InventoryId));
                    break;
                case VRChatEventType.StickerSpawned:
                    StickerSpawnedEvent stickerSpawnedEvent = (StickerSpawnedEvent)vrChatEvent;
                    Task.Run(() => OnInventorySpawn(stickerSpawnedEvent.UserId, stickerSpawnedEvent.InventoryId));
                    break;
                case VRChatEventType.WorldChanged:
                    WorldChangedEvent worldChangedEvent = (WorldChangedEvent)vrChatEvent;
                    OnWorldChange(worldChangedEvent.WorldInstanceInfo);
                    break;
                // Handle other VRChat event types here if needed
                default:
                    break;
            }
        }

        public void OnNext(IInternalEvent internalEvent)
        {
            switch (internalEvent.InternalType)
            {
                case InternalEventType.EmojiAIEvaluation:
                    EmojiAIEvaluationEvent emojiEvaluationEvent = (EmojiAIEvaluationEvent)internalEvent;
                    OnAIImageEvaluation(emojiEvaluationEvent.ImageReference, emojiEvaluationEvent.EvaluationResult);
                    break;
                case InternalEventType.StickerAIEvaluation:
                    StickerAIEvaluationEvent stickerEvaluationEvent = (StickerAIEvaluationEvent)internalEvent;
                    OnAIImageEvaluation(stickerEvaluationEvent.ImageReference, stickerEvaluationEvent.EvaluationResult);
                    break;
                // Handle other internal event types here if needed
                default:
                    _Logger.Debug($"Received unhandled internal event type: {internalEvent.InternalType}");
                    break;
            }

        }

        public void OnError(Exception error)
        {
            // Handle any errors that occur during event observation
            _Logger.Error(error, "An error occurred while observing VRChat events.");
        }

        public void OnCompleted()
        {
            // Handle the completion of the event stream
            _Logger.Debug("The event stream has completed.");
        }

        #endregion

    }
}

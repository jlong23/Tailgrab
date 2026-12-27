using NLog;
using System.Diagnostics.CodeAnalysis;
using Tailgrab.Clients.Ollama;
using Tailgrab.Common;
using Tailgrab.Events.Internal;
using Tailgrab.Events.VRChat;
using Tailgrab.Models;
using Tailgrab.PlayerManagement;
using VRChat.API.Model;

namespace Tailgrab.Manager
{
    public class InventoryManager : IObserver<IInternalEvent>, IObserver<IVRChatEvent>
    {
        protected static readonly Logger _Logger = LogManager.GetCurrentClassLogger();
        private static ServiceRegistry? _ServiceRegistry;

        private Dictionary<string, List<CachedStickerSpawn>> _CachedStickerSpawns = new Dictionary<string, List<CachedStickerSpawn>>();
        private Dictionary<string, List<CachedEvalSpawn>> _CachedEvalSpawns = new Dictionary<string, List<CachedEvalSpawn>>();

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

                    _Logger.Info($"Fetched inventory item: {itemName} / ({item.ItemTypeLabel}) for userId {userId} / InventoryId: {inventoryId} / URL : {itemUrl}");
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

                // We can get Stickers events in the logs before the Player Events
                Player? player = PlayerManager.GetPlayerByUserId(userId);
                if (player != null)
                {
                    _ServiceRegistry.GetPlayerManager().UserInventorySpawnPublic(itemUrl, player, inventoryType);
                } 
                else
                {
                    _Logger.Debug($"User player {userId} not found in PlayerManager. Caching sticker information for later processing.");
                    // Cache the sticker information for later processing when the player is available
                    if (_CachedStickerSpawns.TryGetValue(userId, out var cachedSpawns))
                    {
                        cachedSpawns.Add(new CachedStickerSpawn(userId, inventoryId, itemUrl, inventoryType));
                    }
                    else
                    {
                        _CachedStickerSpawns[userId] = new List<CachedStickerSpawn> { new CachedStickerSpawn(userId, inventoryId, itemUrl, inventoryType) };
                    }
                }
            }
        }


        private void OnWorldChange(WorldInstanceInfo worldInstanceInfo)
        {
            // Clear Cached Data?
            _CachedStickerSpawns.Clear();
        }

        private void OnAIImageEvaluation(ImageReference processItem, ImageEvaluation? evaluated)
        {
            _Logger.Debug($"Processing AI evaluation for inventory item {processItem.InventoryId} / {processItem.ItemType} for user {processItem.UserId}");
            string evaluatedText = string.Empty;
            string aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.NOT_AVAILABLE);
            Player? player = PlayerManager.GetPlayerByUserId(processItem.UserId);

            if (player != null)
            {
                // Push the Images from the pre-cache onto the UI
                if(_CachedStickerSpawns.TryGetValue(processItem.UserId, out var cachedSpawns))
                {
                    _Logger.Debug($"Found {cachedSpawns.Count} cached sticker spawns for user {processItem.UserId}. Processing them now.");
                    foreach (var cachedSpawn in cachedSpawns)
                    {
                        if( cachedSpawn.InventoryId == processItem.InventoryId)
                        {
                            _ServiceRegistry?.GetPlayerManager().UserInventorySpawnPublic(cachedSpawn.ItemUrl, player, cachedSpawn.InventoryType);
                        }
                    }
                    _CachedStickerSpawns.Remove(processItem.UserId);
                }

                evaluatedText = System.Text.Encoding.UTF8.GetString(evaluated?.Evaluation ?? Array.Empty<byte>());
                aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnumMapper.MapEvaluationToEnum(evaluatedText)) ?? AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.INVALID_RESPONSE);
                AIEvalutionEnum aIEvalutionEnum = AIEvalutionEnumMapper.MapEvaluationToEnum(evaluatedText);
                _Logger.Info($"Ollama classification for inventory item {processItem.InventoryId}: {aiClassification}: {evaluatedText}");
                if (aIEvalutionEnum > AIEvalutionEnum.OK && evaluated != null && !evaluated.IsIgnored)
                {
                    PlayerManager.AddPlayerEventByUserId(player.UserId, PlayerEvent.EventType.Emoji, $"AI Evaluation: Spawned Item {processItem.ItemName} ({processItem.ItemType}) was classified {aiClassification}");                                        
                    PlayerManager.AddPlayerEventByUserId(player.UserId, PlayerEvent.EventType.Emoji, $"AI Evaluation Description: {evaluatedText}");
                    player.AddAlertMessage(AlertClassEnum.EmojiSticker, AlertTypeEnum.Nuisance, $"{aiClassification}");
                }

                PlayerInventory inventory = new(processItem.InventoryId, processItem.ItemName, processItem.ItemContentUrl, processItem.ItemType, aiClassification, evaluatedText);
                UpdateInsertPlayerInventory(player, inventory);
            }
            else
            {
                _Logger.Warn($"Player with userId {processItem.UserId} not found in PlayerManager. Cannot process AI evaluation for inventory item {processItem.InventoryId}.");

                if( _CachedEvalSpawns.TryGetValue(processItem.UserId, out var cachedEvalSpawns))
                {
                    cachedEvalSpawns.Add(new CachedEvalSpawn(processItem, evaluated));
                }
                else
                {
                    _CachedEvalSpawns[processItem.UserId] = new List<CachedEvalSpawn> { new CachedEvalSpawn(processItem, evaluated) };
                }
            }
        }

        private void UpdateInsertPlayerInventory(Player player, PlayerInventory inventory)
        {
            _Logger.Debug($"Updating/Inserting inventory item {inventory.InventoryId} for user {player.UserId}");        
            List<PlayerInventory> inventoryList = player.Inventory;
            foreach (var inv in inventoryList)
            {
                if (inv.InventoryId == inventory.InventoryId)
                {
                    _Logger.Debug($"Found existing inventory item {inventory.InventoryId} for user {player.UserId}. Updating it.");
                    inv.ItemName = inventory.ItemName;
                    inv.ItemUrl = inventory.ItemUrl;
                    inv.InventoryType = inventory.InventoryType;
                    inv.AIEvaluation = inventory.AIEvaluation;
                    inv.EvaluatedText = inventory.EvaluatedText;
                    return;
                }
            }

            player.Inventory.Add(inventory);
            PlayerManager.AddPlayerEventByUserId(player.UserId, PlayerEvent.EventType.Emoji, $"Spawned Item: {inventory.ItemName} ({inventory.InventoryId})");
            PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
        }

        public void OnUserLoadedFully(string userId)
        {
            _Logger.Debug($"User {userId} has fully loaded. Processing any cached AI evaluations for this user.");
            if (_CachedEvalSpawns.TryGetValue(userId, out var cachedEvalSpawns))
            {
                foreach (var cachedEval in cachedEvalSpawns)
                {
                    OnAIImageEvaluation(cachedEval.ProcessItem, cachedEval.ImageEvaluation);
                }
                _CachedEvalSpawns.Remove(userId);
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
                case InternalEventType.UserLoadedFully:
                    UserLoadedFullyEvent userLoadedFullyEvent = (UserLoadedFullyEvent)internalEvent;
                    OnUserLoadedFully(userLoadedFullyEvent.UserId);
                    break;
                // Handle other internal event types here if needed
                default:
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

    internal class CachedStickerSpawn
    {
        public string UserId { get; set; }
        public string InventoryId { get; set; }
        public DateTime Timestamp { get; set; }
        public string ItemUrl { get; set; }
        public string InventoryType { get; set; }

        public ImageEvaluation? EvaluationResult { get; set; } = null;

        public CachedStickerSpawn(string userId, string inventoryId, string itemUrl, string inventoryType)
        {
            UserId = userId;
            InventoryId = inventoryId;
            ItemUrl = itemUrl;
            InventoryType = inventoryType;
            Timestamp = DateTime.UtcNow;
        }
    }

    internal class CachedEvalSpawn
    {
        public ImageReference ProcessItem { get; init; }
        public ImageEvaluation? ImageEvaluation { get; init; }

        public CachedEvalSpawn(ImageReference processItem, ImageEvaluation? imageEvaluation)
        {
            ProcessItem = processItem;
            ImageEvaluation = imageEvaluation;
        }
    }
}

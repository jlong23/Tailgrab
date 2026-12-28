using NLog;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Text;
using System.Text.Json;
using Tailgrab.Clients.OBS;
using Tailgrab.Clients.XSOverlay;
using Tailgrab.Common;
using Tailgrab.Events.Internal;
using Tailgrab.Events.VRChat;
using Tailgrab.LineHandler;
using Tailgrab.Manager;
using Tailgrab.Models;
using VRChat.API.Model;
using static Tailgrab.Clients.VRChat.VRChatClient;

namespace Tailgrab.PlayerManagement
{
    public class PlayerManager : IObserver<IVRChatEvent>, IObserver<IInternalEvent>
    {
        private ServiceRegistry _ServiceRegistry;
        public PlayerManager( [Required] ServiceRegistry registry)
        {   
            _ServiceRegistry = registry;

            _UserNotes = _ServiceRegistry.GetVRChatAPIClient().GetUserNotes();
        }

        private static Dictionary<string, Player> playersByUserId = [];
        private static Dictionary<int, string> userIdByNetworkId = [];
        private static Dictionary<string, string> userIdByDisplayName = [];
        private static Dictionary<string, string> avatarByDisplayName = [];
        private static Dictionary<string, PlayerAvatar> playerAvatarByName = [];
        private static string? _selectedUserId;

        private static Dictionary<string, List<PlayerEvent>> _CachedPlayerEvents = [];
        public static WorldInstanceInfo CurrentSession = new WorldInstanceInfo(string.Empty, string.Empty);

        public string LastPlayerLeaveEventDisplayName { get; set; } = string.Empty;
        public string LastPlayerLeaveEventUserId { get; set; } = string.Empty;

        public static readonly AnsiColor COLOR_PREFIX_LEAVE = AnsiColor.Yellow;
        public static readonly AnsiColor COLOR_PREFIX_JOIN = AnsiColor.Green;
        public static readonly AnsiColor COLOR_RESET = AnsiColor.Reset;
        protected static readonly Logger _Logger = LogManager.GetCurrentClassLogger();

        private List<UserNote> _UserNotes = new List<UserNote>();
        public List<UserNote> UserNotes
        {
            get
            {
                return _UserNotes;
            }
        }


        // Event for UI and other listeners
        public static event EventHandler<PlayerChangedEventArgs>? PlayerChanged;

        public static Player? GetPlayerByDisplayName(string displayName)
        {
            if (userIdByDisplayName.TryGetValue(displayName, out string? userId))
            {
                return GetPlayerByUserId(userId);
            }
            return null;
        }

        public Player? GetPlayerByNetworkId(int networkId)
        {

            if (userIdByNetworkId.TryGetValue(networkId, out string? displayName))
            {
                return GetPlayerByDisplayName(displayName);
            }
            return null;
        }

        public static Player? GetPlayerByUserId(string userId)
        {
            playersByUserId.TryGetValue(userId, out Player? player);
            return player;
        }

        public static List<Player> FindPlayersByAvatar(string avatarName)
        {
            List<Player> matchingPlayers = [];
            foreach (var player in playersByUserId.Values)
            {
                if (player.AvatarName.Equals(avatarName, StringComparison.Ordinal))
                {
                    matchingPlayers.Add(player);
                }
            }
            return matchingPlayers;
        }

        public static PlayerAvatar? GetPlayerAvatarByName(string avatarName)
        {
            if (playerAvatarByName.TryGetValue(avatarName, out PlayerAvatar? playerAvatar))
            {
                return playerAvatar;
            }
            return null;
        }

        public static void SetPlayerAvatarByName(string avatarName, PlayerAvatar playerAvatar)
        {
            playerAvatarByName[avatarName] = playerAvatar;
        }

        public static void SetAvatarByDisplayName(string playerName, string avatarName)
        {
            avatarByDisplayName[playerName] = avatarName;
        }

        public static void OnPlayerChanged(PlayerChangedEventArgs.ChangeType changeType, Player player)
        {
            try
            {
                PlayerChanged?.Invoke(null, new PlayerChangedEventArgs(changeType, player));
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, "Error raising PlayerChanged event");
            }
        }

        public static void OnPlayerChanged(PlayerChangedEventArgs.ChangeType changeType, string displayName)
        {
            try
            {
                Player? player = GetPlayerByDisplayName(displayName);
                if (player != null)
                {
                    PlayerChanged?.Invoke(null, new PlayerChangedEventArgs(changeType, player));
                }
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, "Error raising PlayerChanged event");
            }
        }

        public async Task<WorldInstanceInfo> GetWorldInstanceInfo(string worldId, string instanceId)
        {

            WorldInstanceInfo worldInfo = new WorldInstanceInfo(worldId, instanceId);

            if (!string.IsNullOrEmpty(worldInfo.WorldId))
            {
                World? worldData = await _ServiceRegistry.GetVRChatAPIClient().GetWorldInfo(worldInfo.WorldId);
                if (worldData != null)
                {
                    worldInfo.WorldName = worldData.Name ?? string.Empty;
                }
            }

            if (!string.IsNullOrEmpty(worldInfo.GroupId))
            {
                Result<Group?> groupResult = _ServiceRegistry.GetVRChatAPIClient().GetGroupById(worldInfo.GroupId);
                if (groupResult.Value != null)
                {
                    worldInfo.GroupName = groupResult.Value.Name ?? string.Empty;
                }
            }

            if (!string.IsNullOrEmpty(worldInfo.UserId))
            {
                User? userData = _ServiceRegistry.GetVRChatAPIClient().GetProfile(worldInfo.UserId);
                if (userData != null)
                {
                    worldInfo.UserName = userData.DisplayName ?? string.Empty;
                }
            }

            ClearOBSLogMessage();
            SendOBSLogMessage($"Joining {worldInfo.ToStatusString()}", "yellow");

            return worldInfo;
        }

        public static IEnumerable<Player> GetAllPlayers()
        {
            return playersByUserId.Values;
        }

        public static IEnumerable<Player> GetAllPlayersByAvatarId(string avatarId)
        {
            return playersByUserId.Values.Where(p => p.AvatarId == avatarId);
        }

        public static int GetPlayerCount()
        {
            return playersByUserId.Count;
        }

        public static void LogAllPlayers(AbstractLineHandler handler)
        {
            if (handler.LogOutput)
            {
                foreach (var player in playersByUserId.Values)
                {
                    PrintPlayerInfo(player);
                }
            }
        }

        public Player? UserInventorySpawnPublic(string imageUri, Player player, string contentType)
        {
            bool recordImageEvent = ConfigStore.GetStoredKeyBool(CommonConst.Registry_OBS_UserImageSpawnEvents, false);
            if (recordImageEvent)
            {
                if (player != null)
                {
                    _Logger.Info($"UserInventorySpawnPublic( {imageUri}, {player.DisplayName}, {contentType}");

                    OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                    if (obsClient != null)
                    {
                        var contentDict = new Dictionary<string, string>
                        {
                            { "content", $"<dl>{player.ToHTML(true)}</dl>" },
                            { "thumbnailUrl", imageUri },
                            { "contentType", contentType }
                        };
                        string html = BuildHtmlContent("Image_Template.html", contentDict);

                        SendOBSLogMessage($"{player.DisplayName} spawned {contentType}", "yellow");
                        Task.Run(() => obsClient.ImageExposeEvent(html, player, contentType)).GetAwaiter().GetResult();
                    }
                }
            }

            return player;
        }

        public static Player? SelectedUser(string userId)
        {
            ClearSelectedUser();

            Player? player = GetPlayerByUserId(userId);
            if (player != null)
            {
                _selectedUserId = player.UserId;
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Selected, player);
            }

            return player;
        }

        public static void ClearSelectedUser()
        {
            if (_selectedUserId == null)
            {
                return;
            }

            Player? player = GetPlayerByUserId(_selectedUserId);
            _selectedUserId = null;

            if (player != null)
            {
                _Logger.Info($"Clearing selected user: {player.DisplayName}");
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Deselected, player);
            }
            else
            {
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Deselected,
                    new Player(string.Empty, string.Empty, CurrentSession));
            }
        }

        public static Player? GetSelectedUser()
        {
            return _selectedUserId == null ? null : GetPlayerByUserId(_selectedUserId);
        }

        public static Player? AddPlayerEventByDisplayName(string displayName, PlayerEvent.EventType eventType, string eventDescription)
        {
            if (userIdByDisplayName.TryGetValue(displayName, out string? userId))
            {
                // If we have a userId, we can add the event directly to the player
                return AddPlayerEventByUserId(userId, eventType, eventDescription);
            } 
            else
            {
                // Store the Events in the Cache when we get the userId later, we can add them to the player
                if (_CachedPlayerEvents.TryGetValue(displayName, out var events))
                {
                    events.Add(new PlayerEvent(eventType, eventDescription));
                    _CachedPlayerEvents[displayName] = events;
                }
                else
                {
                    _CachedPlayerEvents[displayName] = new List<PlayerEvent> { new PlayerEvent(eventType, eventDescription) };
                }
            }

            return null;
        }

        public static Player? AddPlayerEventByUserId(string userId, PlayerEvent.EventType eventType, string eventDescription)
        {
            if (playersByUserId.TryGetValue(userId, out Player? player))
            {
                PlayerEvent newEvent = new(eventType, eventDescription);
                player.AddEvent(newEvent);
                return player;
            }

            return null;
        }

        private static void PrintPlayerInfo(Player player)
        {
            _Logger.Info($"{COLOR_PREFIX_LEAVE.GetAnsiEscape()}Player Left: \n{player}{COLOR_RESET.GetAnsiEscape()}");
        }

        internal static void AddPenEventByDisplayName(string displayName, string eventText)
        {
            Player? player = GetPlayerByDisplayName(displayName);
            if (player != null)
            {
                player.PenActivity = eventText;
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }
        }

        public Player? UpdatePlayerUserFromVRCProfile(VRChatUserProfileEntry vrcProfile, string profileHash)
        {
            if (vrcProfile != null && vrcProfile.UserId != null)
            {
                TailgrabDBContext dbContext = _ServiceRegistry.GetDBContext();
                Player? player = GetPlayerByUserId(vrcProfile.UserId);
                if (player != null)
                {
                    player.DateJoined = vrcProfile.JoinDate;
                    _Logger.Debug($"Updated UserInfo for userInfo {vrcProfile.DisplayName} (ID: {vrcProfile.UserId}) with DateJoined: {vrcProfile.JoinDate} and ProfileHash: {profileHash}; {player.ProfileElapsedTime}");
                }

                // Update or create UserInfo record with elapsed time
                UserInfo? userInfo = dbContext.UserInfos.Find(vrcProfile.UserId);
                if (userInfo != null)
                {
                    userInfo.DateJoined = vrcProfile.JoinDate;
                    userInfo.UpdatedAt = DateTime.UtcNow;
                    userInfo.LastProfileChecksum = profileHash;
                    dbContext.UserInfos.Update(userInfo);
                }
                else
                {
                    userInfo = new UserInfo
                    {
                        DisplayName = vrcProfile.DisplayName,
                        UserId = vrcProfile.UserId,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow,
                        DateJoined = vrcProfile.JoinDate,
                        LastProfileChecksum = profileHash
                    };
                    dbContext.Add(userInfo);
                }
                dbContext.SaveChanges();


                return player;
            }
            else
            {
                _Logger.Warn($"Attempted to update player userInfo info from VRC user, but user was null");
                return null;
            }
        }

        #region Player Selection Event Handling
        private Player? _selectedPlayer = null;
        public Player? SelectedPlayer 
        { 
            get => _selectedPlayer;
            set
            {
                if (_selectedPlayer != value)
                {
                    _selectedPlayer = value;
                    OnSelectedPlayerChanged();
                }
            }
        }

        private void OnSelectedPlayerChanged()
        {
            try
            {
                var notificationData = new
                {
                    selectedPlayer = _selectedPlayer != null ? new
                    {
                        displayName = _selectedPlayer.DisplayName,
                        userId = _selectedPlayer.UserId,
                        isFriend = _selectedPlayer.IsFriend,
                        isWatched = _selectedPlayer.IsWatched
                    } : null,
                    timestamp = DateTime.UtcNow
                };

                _ServiceRegistry.GetSubscriptionManager().PublishNotification("selected_player_changed", notificationData);
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, "Error publishing selected player change notification");
            }
        }

        public void TailgrabPanel_PlayerSelected(object? sender, PlayerSelectedEventArgs e)
        {
            switch (e.Type)
            {
                case PlayerSelectedEventArgs.ChangeType.Selected:
                    SelectedPlayer = e.Player;
                    break;
                case PlayerSelectedEventArgs.ChangeType.Cleared:
                    SelectedPlayer = null;
                    break;
            }
        }
        #endregion

        #region Alert Color Management
        public static string GetAlertColor(AlertClassEnum alertClass, AlertTypeEnum alertType)
        {
            string alertKey = alertClass switch
            {
                AlertClassEnum.Avatar => CommonConst.Avatar_Alert_Key,
                AlertClassEnum.Group => CommonConst.Group_Alert_Key,
                AlertClassEnum.Profile => CommonConst.Profile_Alert_Key,
                AlertClassEnum.Print => CommonConst.Profile_Alert_Key,
                AlertClassEnum.EmojiSticker => CommonConst.Profile_Alert_Key,
                _ => CommonConst.Profile_Alert_Key

            };

            string key = CommonConst.ConfigRegistryPath + "\\" + alertKey + "\\" + alertType.ToString();
            return ConfigStore.GetStoredKeyString(key, CommonConst.Color_Alert_Key) ?? "None";
        }

        #endregion

        #region Event Handling Consumers

        public string LocalAvatarId { get; set; } = string.Empty;

        private void OnAvatarSecurityURI(string securityId)
        {
            string avatarId = string.Empty;

            if (string.IsNullOrEmpty(LocalAvatarId))
                return;

            avatarId = LocalAvatarId;

            // Check if the securityId is valid and matches the local avatar ID
            string? securityFile = _ServiceRegistry.GetVRChatAPIClient().GetAvatarSecurityFile(securityId);
            if (!string.IsNullOrEmpty(securityFile))
            {
                _Logger.Info($"SecurityFileURI: Security file retrieved for avatar {avatarId} with security ID {securityId}");

                try
                {
                    string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string tailgrabDataDir = Path.Combine(userProfile, "AppData", "Local", "Tailgrab");
                    string securityDir = Path.Combine(tailgrabDataDir, "SecurityFiles");

                    Directory.CreateDirectory(securityDir);

                    string securityFilePath = Path.Combine(securityDir, $"{avatarId}_Security.json");

                    var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
                    var jsonDoc = JsonDocument.Parse(securityFile);
                    string prettyJson = JsonSerializer.Serialize(jsonDoc.RootElement, jsonOptions);

                    System.IO.File.WriteAllText(securityFilePath, prettyJson);
                    _Logger.Info($"Security file saved to {securityFilePath}");
                }
                catch (Exception ex)
                {
                    _Logger.Error(ex, $"Failed to save security file for avatar {avatarId}");
                }
            }
            else
            {
                _Logger.Warn($"SecurityFileURI: No security file found for avatar {avatarId} with security ID {securityId}");
            }
        }

        private void ClearSecurityFileURI()
        {
            LocalAvatarId = string.Empty;
        }

        private UserNote? FindUserNote(string userId)
        {
            return _UserNotes.FirstOrDefault(note => note.TargetUserId == userId);
        }


        private void OnPlayerJoined(string userId, string displayName, bool logOutput)
        {
            Player? player;
            if (!playersByUserId.TryGetValue(userId, out Player? value))
            {
                player = new Player(userId, displayName, CurrentSession);
                if (logOutput)
                    _Logger.Info($"{COLOR_PREFIX_JOIN.GetAnsiEscape()}Player Joined: {displayName} (ID: {userId}){COLOR_RESET.GetAnsiEscape()}");

                if (_CachedPlayerEvents.TryGetValue(displayName, out var events))
                {
                    player.Events.AddRange(events);
                    _CachedPlayerEvents.Remove(displayName);
                }
            }
            else
            {
                // If existing, treat as update (display name may have changed etc.)
                player = value;
                if (player.DisplayName != displayName)
                {
                    // remove old display-name mapping if present
                    if (!string.IsNullOrEmpty(player.DisplayName))
                        userIdByDisplayName.Remove(player.DisplayName);

                    player.DisplayName = displayName;
                }
            }

            if (player == null)
            {
                _Logger.Error("PlayerJoined: Failed to create or retrieve player instance.");
                return;
            }

            UserNote? userNote = FindUserNote(userId);
            if(userNote != null)
            {
                player.Events.Add(new PlayerEvent(PlayerEvent.EventType.Moderation, $"User Note: {userNote.Note}"));
            }

            // Check for existing avatar mapping
            if (avatarByDisplayName.TryGetValue(displayName, out string? avatarName))
            {
                if (avatarName != null)
                {
                    player.AvatarName = avatarName;
                    player.Events.Add(new PlayerEvent(PlayerEvent.EventType.AvatarChange, $"Joined with Avatar: {avatarName}"));
                    if (logOutput)
                        _Logger.Info($"{COLOR_PREFIX_JOIN.GetAnsiEscape()}\tAvatar on Join: {avatarName}{COLOR_RESET.GetAnsiEscape()}");
                }
            }

            _ServiceRegistry.GetGroupManager().CheckUserGroups(userId);
            _ServiceRegistry.GetOllamaAPIClient().CheckUserProfile(userId);
            playersByUserId[userId] = player;
            userIdByDisplayName[displayName] = player.UserId;

            OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Added, player);

            SendOBSLogMessage($"Player Joined: {displayName} (ID: {userId})", "green");
        }

        public void OnPlayerLeft(string userId, string displayName, bool logOutput)
        {
            LastPlayerLeaveEventDisplayName = displayName;
            LastPlayerLeaveEventUserId = userId;

            Player? player = GetPlayerByDisplayName(displayName);
            if (player != null)
            {
                player.InstanceEndTime = DateTime.Now;
                TimeSpan timeDifference = (TimeSpan)(player.InstanceEndTime - player.InstanceStartTime);
                _Logger.Debug($"{displayName} session time: {timeDifference.TotalMinutes} minutes");
                TailgrabDBContext dBContext = _ServiceRegistry.GetDBContext();

                // Update or create UserInfo record with elapsed time
                UserInfo? user = dBContext.UserInfos.Find(player.UserId);
                if (user == null)
                {
                    user = new UserInfo
                    {
                        DisplayName = player.DisplayName,
                        UserId = player.UserId,
                        CreatedAt = DateTime.Now,
                        UpdatedAt = DateTime.Now,
                        ElapsedMinutes = timeDifference.TotalMinutes
                    };
                    dBContext.Add(user);
                    dBContext.SaveChanges();
                }
                else
                {
                    user.DisplayName = player.DisplayName;
                    user.UpdatedAt = DateTime.Now;
                    user.ElapsedMinutes += timeDifference.TotalMinutes;
                    dBContext.Update(user);
                    dBContext.SaveChanges();
                }

                // Raise event with updated player before removing from internal dictionaries
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Removed, player);

                userIdByDisplayName.Remove(displayName);
                avatarByDisplayName.Remove(displayName);
                userIdByNetworkId.Remove(player.NetworkId);
                playersByUserId.Remove(player.UserId);
                if (logOutput)
                {
                    PrintPlayerInfo(player);
                }

                SendOBSLogMessage($"Player Left: {displayName} (ID: {userId})", "orange");
            }
        }

        private void OnVoteToKickGroupMod(string displayName, string initiatedBy)
        {
            Player? player = AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.Moderation, $"Vote kick requested against player by {initiatedBy}.");
            if (player != null)
            {
                player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Nuisance, $"VTK");

                OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                if (obsClient != null)
                {
                    var contentDict = new Dictionary<string, string>
                    {
                        { "content", $"<dl>{player.ToHTML(true)}</dl>" },
                        { "thumbnailUrl", player.ProfileImage }
                    };
                    string html = BuildHtmlContent("VTK_Template.html", contentDict);

                    Task.Run(() => obsClient.VTKRecording(player, html)).GetAwaiter().GetResult();
                    SendOBSLogMessage($"Player Vote to Kick: {player.DisplayName} / initiated by {initiatedBy}", "red");
                }
            }
        }

        private void OnVoteToKick(string displayName, bool initiated)
        {
            Player? player = AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.Moderation, $"Vote to Kick {(initiated ? "initiated" : "requested")} against player {displayName}.");
            if (player != null)
            {
                player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Nuisance, $"VTK");

                OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                if (obsClient != null)
                {
                    var contentDict = new Dictionary<string, string>
                    {
                        { "content", $"<dl>{player.ToHTML(true)}</dl>" },
                        { "thumbnailUrl", player.ProfileImage }
                    };
                    string html = BuildHtmlContent("VTK_Template.html", contentDict);

                    Task.Run(() => obsClient.VTKRecording(player, html)).GetAwaiter().GetResult();
                    SendOBSLogMessage($"Player Vote to Kick: {player.DisplayName} / {(initiated ? "initiated" : "requested")}", "red");
                }
            }
        }

        private void OnPlayerModerationEvent(string userId, string moderationType)
        {
            Player? player = GetPlayerByUserId(userId);
            if (player != null)
            {
                player.AddAlertMessage(AlertClassEnum.Moderation, AlertTypeEnum.Nuisance, $"User has been flagged for moderation: {moderationType}");
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);

                OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                if (obsClient != null)
                {
                    var contentDict = new Dictionary<string, string>
                    {
                        { "content", $"<dl>{player.ToHTML(true)} Moderation Type: {moderationType}</dl>" },
                        { "thumbnailUrl", player.ProfileImage }
                    };

                    string html = BuildHtmlContent("VTK_Template.html", contentDict);
                    Task.Run(() => obsClient.EventPlayerModeration(player, html));
                    SendOBSLogMessage($"Player Moderation: {player.DisplayName} / {moderationType}", "red");
                }
            }
        }

        private void OnAssignPlayerNetworkId(string displayName, int networkId)
        {
            _Logger.Info($"Assigned Network ID {networkId} to player {displayName} (ID: {networkId}");
            userIdByNetworkId[networkId] = displayName;
            AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.PenActivity, $"Assigned Network ID {networkId} to player {displayName}.");
            
            Player? player = GetPlayerByDisplayName(displayName);
            if( player != null)
            {
                player.NetworkId = networkId;
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }
        }

        private void OnPenNetworkChange(string displayName, string penColor, bool isFrom)
        {
            Player? player = GetPlayerByDisplayName(displayName);
            if (player != null)
            {
                player.PenActivity = $"{(isFrom ? "Lost" : "Took")} Pen '{penColor}'.";
                AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.PenActivity, player.PenActivity);
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }
        }


        private void OnLiftUpErrorHandler(bool logOutput)
        {
            if (string.IsNullOrEmpty(LastPlayerLeaveEventUserId) || string.IsNullOrEmpty(LastPlayerLeaveEventDisplayName))
            {
                _Logger.Warn("LiftUpErrorHandler: Last player leave event data is missing. Cannot retrieve user profile.");
                return;
            }

            // Most of this is OnPlayerJoined logic, but we are handling a leave event that is likely due to a LIFTUP error, so we want to re-add the player and log the error.
            string userId = LastPlayerLeaveEventUserId;
            string displayName = LastPlayerLeaveEventDisplayName;

            Player? player;
            if (!playersByUserId.TryGetValue(userId, out Player? value))
            {
                player = new Player(userId, displayName, CurrentSession);
                if (logOutput)  
                    _Logger.Info($"{COLOR_PREFIX_JOIN.GetAnsiEscape()}LIFTUP Joined: {displayName} (ID: {userId}){COLOR_RESET.GetAnsiEscape()}");
            }
            else
            {
                // If existing, treat as update (display name may have changed etc.)
                player = value;
                if (player.DisplayName != displayName)
                {
                    // remove old display-name mapping if present
                    if (!string.IsNullOrEmpty(player.DisplayName))
                    {
                        userIdByDisplayName.Remove(player.DisplayName);
                    }
                    player.DisplayName = displayName;
                }
            }

            _ServiceRegistry.GetGroupManager().CheckUserGroups(userId);
            _ServiceRegistry.GetOllamaAPIClient().CheckUserProfile(userId);
            playersByUserId[userId] = player;
            userIdByDisplayName[displayName] = player.UserId;

            OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Added, player);

            if (player != null)
            {
                player.InstanceEndTime = DateTime.Now;
                TimeSpan timeDifference = (TimeSpan)(player.InstanceEndTime - player.InstanceStartTime);
                _Logger.Debug($"{displayName} session time: {timeDifference.TotalMinutes} minutes");
                TailgrabDBContext dBContext = _ServiceRegistry.GetDBContext();

                // Update or create UserInfo record with elapsed time
                UserInfo? user = dBContext.UserInfos.Find(player.UserId);
                if (user == null)
                {
                    user = new UserInfo
                    {
                        DisplayName = player.DisplayName,
                        UserId = player.UserId,
                        CreatedAt = DateTime.Now,
                        UpdatedAt = DateTime.Now,
                        ElapsedMinutes = timeDifference.TotalMinutes
                    };
                    dBContext.Add(user);
                    dBContext.SaveChanges();
                }
                else
                {
                    user.DisplayName = player.DisplayName;
                    user.UpdatedAt = DateTime.Now;
                    user.ElapsedMinutes += timeDifference.TotalMinutes;
                    dBContext.Update(user);
                    dBContext.SaveChanges();
                }

                player.AddAlertMessage(AlertClassEnum.Moderation, AlertTypeEnum.Crasher, $"User has LIFTUP Error: {LastPlayerLeaveEventDisplayName}");

                // Raise event with updated player before removing from internal dictionaries
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Removed, player);

                userIdByDisplayName.Remove(displayName);
                avatarByDisplayName.Remove(displayName);
                userIdByNetworkId.Remove(player.NetworkId);
                playersByUserId.Remove(player.UserId);
                if (logOutput)
                    PrintPlayerInfo(player);

                SendOBSLogMessage($"LIFTUP ERROR: {displayName} (ID: {userId})", "red");
                
                OverlayManager overlay = _ServiceRegistry.GetXSOverlay();
                Image? groupAlert = null;
                Task.Run(() => overlay.SendNotification(
                    AlertTypeEnum.Crasher,
                    "<b>LIFTUP ERROR Alert</b>",
                    $"<b>{player.DisplayName}</b> a VRChat Client LIFTUP Error.",
                    groupAlert));

                SoundManager? soundManager = _ServiceRegistry.GetSoundManager();
                soundManager?.PlayAlertSound(CommonConst.Group_Alert_Key, AlertTypeEnum.Crasher);

                return;
            }

            _Logger.Warn("LiftUpErrorHandler: Could not retrieve user profile VRC.");
        }

        private void OnWorldSessionChange(WorldInstanceInfo worldInfo, bool logChanges)
        {
            if(worldInfo != null)
            {
                CurrentSession = worldInfo;
                Task.Run(() => _ServiceRegistry.GetXSOverlay().Initialize());

                bool recordImageEvent = ConfigStore.GetStoredKeyBool(CommonConst.Registry_OBS_StartRecordOnWorldJoin, false);
                if (recordImageEvent)
                {
                    OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                    if (obsClient != null)
                    {
                        Task.Run(() => obsClient.SessionRecording(true, worldInfo));
                    }
                }

                SendOBSLogMessage($"World Session Changed: {worldInfo.ToInstanceId()}", "green");

                RemoveAllPlayers(logChanges);
            }
        }

        private void OnSessionClose(bool logChanges)
        {
            bool recordImageEvent = ConfigStore.GetStoredKeyBool(CommonConst.Registry_OBS_StartRecordOnWorldJoin, false);
            if (recordImageEvent)
            {
                OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                if (obsClient != null)
                {
                    Task.Run(() => obsClient.SessionRecording(false, CurrentSession));
                }
            }

            RemoveAllPlayers(logChanges);
        }

        private void OnGroupModerationEvent(string displayName, string action)
        {
            string eventDescription = $"User has been {action}";
            Player? player = AddPlayerEventByDisplayName(displayName, PlayerEvent.EventType.Moderation, eventDescription);
            if (player != null)
            {
                player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Nuisance, $"{action}");

                var contentDict = new Dictionary<string, string>
                    {
                        { "content", $"<dl>{player.ToHTML(true)}</dl>" },
                        { "thumbnailUrl", player.ProfileImage },
                        { "action", action },
                        { "displayName", player.DisplayName }   
                    };

                OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
                if (obsClient != null)
                {
                    string html = BuildHtmlContent("BanKickWarn_Template.html", contentDict);
                    Task.Run(() => obsClient.BanKickWarnRecording(player, html, action)).GetAwaiter().GetResult();
                    SendOBSLogMessage($"{player.DisplayName} has been {action}", "red");
                }
            }
        }

        private void OnPlayerPropSpawned(string userId, string propId)
        {
            Player? player = GetPlayerByUserId(userId);
            if (player != null)
            {
                PropsResponse? propInfo = Task.Run(() => _ServiceRegistry.GetVRChatAPIClient().GetPropById(propId)).Result;
                if (propInfo != null)
                {
                    player.AddEvent(new PlayerEvent(PlayerEvent.EventType.Print, $"Spawned Prop: {propId}/{propInfo.Name}"));
                    OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
                }
            }
        }

        private void RemoveAllPlayers(bool logChanges)
        {
            // Notify removed for each player
            foreach (var player in playersByUserId.Values)
            {
                player.InstanceEndTime = DateTime.Now;
                if (logChanges)
                {
                    PrintPlayerInfo(player);
                }
                OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Removed, player);
            }

            // Reset Cache Collections
            userIdByNetworkId.Clear();
            playersByUserId.Clear();
            userIdByDisplayName.Clear();
            playerAvatarByName.Clear();
            _CachedPlayerEvents.Clear();

            // @TODO these need to be handled by the Quit Event in their own respective services, but for now we will clear them here to avoid stale data
            _ServiceRegistry.GetGroupManager().ClearQueue();
            _ServiceRegistry.GetOllamaAPIClient().ClearQueue();

            // Also a global cleared notification (consumers may want to reset)
            OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Cleared, new Player("", "", CurrentSession) { InstanceStartTime = DateTime.MinValue });
        }

        private string BuildHtmlContent(string templateFileName, Dictionary<string, string> contentDict)
        {
            string html = Utility.GetHTMLResource("HtmlTemplates", templateFileName);
            foreach (var kvp in contentDict)
            {
                html = html.Replace($"{{{kvp.Key}}}", kvp.Value);
            }

            return html;
        }

        private void SendOBSLogMessage(string message, string color)
        {
            OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
            if (obsClient != null)
                obsClient.AddMessage(message, color);
        }

        private void ClearOBSLogMessage()
        {
            OBSClient? obsClient = _ServiceRegistry.GetOBSClient();
            if (obsClient != null)
                obsClient.ClearMessages();
        }

        #endregion

        #region IObserver<IVRChatEvent> Implementation
        public void OnNext(IVRChatEvent vrChatEvent)
        {
            try
            {
                switch (vrChatEvent.VRChatEventType)
                {
                    case VRChatEventType.AvatarSecurityChange:
                        AvatarSecurityReportEvent avatarSecurityReportEvent = (AvatarSecurityReportEvent)vrChatEvent;
                        OnAvatarSecurityURI(avatarSecurityReportEvent.SecurityURI);
                        break;
                    case VRChatEventType.LiftupError:
                        LiftupErrorEvent liftupErrorEvent = (LiftupErrorEvent)vrChatEvent;
                        OnLiftUpErrorHandler(liftupErrorEvent.LogChanges);
                        break;
                    case VRChatEventType.PenNetworkChange:
                        PenNetworkChangeEvent penNetworkChangeEvent = (PenNetworkChangeEvent)vrChatEvent;
                        OnPenNetworkChange(penNetworkChangeEvent.DisplayName, penNetworkChangeEvent.PenColor, penNetworkChangeEvent.IsFrom);
                        break;
                    case VRChatEventType.PlayerJoined:
                        PlayerJoinedEvent playerJoinedEvent = (PlayerJoinedEvent)vrChatEvent;
                        OnPlayerJoined(playerJoinedEvent.UserId, playerJoinedEvent.DisplayName, playerJoinedEvent.LogOutput);
                        break;
                    case VRChatEventType.PlayerLeft:
                        PlayerLeftEvent playerLeftEvent = (PlayerLeftEvent)vrChatEvent;
                        OnPlayerLeft(playerLeftEvent.UserId, playerLeftEvent.DisplayName, playerLeftEvent.LogOutput);
                        break;
                    case VRChatEventType.PlayerSelected:
                        PlayerSelectedEvent playerSelectedEvent = (PlayerSelectedEvent)vrChatEvent;
                        SelectedUser(playerSelectedEvent.UserId);
                        break;
                    case VRChatEventType.PlayerDeselected:
                        PlayerDeselectedEvent playerDeselectedEvent = (PlayerDeselectedEvent)vrChatEvent;
                        ClearSelectedUser();
                        break;
                    case VRChatEventType.PlayerGroupModeration:
                        PlayerGroupModerationEvent playerGroupModerationEvent = (PlayerGroupModerationEvent)vrChatEvent;
                        OnGroupModerationEvent(playerGroupModerationEvent.DisplayName, playerGroupModerationEvent.ModerationType);
                        break;
                    case VRChatEventType.PlayerModeration:
                        PlayerModerationEvent playerModerationEvent = (PlayerModerationEvent)vrChatEvent;
                        OnPlayerModerationEvent(playerModerationEvent.UserId, playerModerationEvent.ModerationType);
                        break;
                    case VRChatEventType.PlayerNetwork:
                        PlayerNetworkEvent playerNetworkEvent = (PlayerNetworkEvent)vrChatEvent;
                        OnAssignPlayerNetworkId(playerNetworkEvent.DisplayName, playerNetworkEvent.NetworkId);
                        break;
                    case VRChatEventType.PropSpawned:
                        PropSpawnedEvent propSpawnedEvent = (PropSpawnedEvent)vrChatEvent;
                        OnPlayerPropSpawned(propSpawnedEvent.UserId, propSpawnedEvent.PropId);
                        break;
                    case VRChatEventType.VTKGroupModeration:
                        VTKGroupModerationEvent vtkGroupModerationEvent = (VTKGroupModerationEvent)vrChatEvent;
                        OnVoteToKickGroupMod(vtkGroupModerationEvent.DisplayName, vtkGroupModerationEvent.InitiatedByDisplayName);
                        break;
                    case VRChatEventType.VTKInitiated:
                        VTKInitiatedEvent vtkInitiatedEvent = (VTKInitiatedEvent)vrChatEvent;
                        OnVoteToKick(vtkInitiatedEvent.DisplayName, true);
                        break;
                    case VRChatEventType.VTKRequested:
                        VTKRequestedEvent vtkRequestedEvent = (VTKRequestedEvent)vrChatEvent;
                        OnVoteToKick(vtkRequestedEvent.DisplayName, false);
                        break;
                    case VRChatEventType.WorldChanged:
                        WorldChangedEvent worldChangedEvent = (WorldChangedEvent)vrChatEvent;
                        OnWorldSessionChange(worldChangedEvent.WorldInstanceInfo, worldChangedEvent.LogChanges);
                        break;
                    case VRChatEventType.Quit:
                        QuitEvent quitEvent = (QuitEvent)vrChatEvent;
                        OnSessionClose(quitEvent.LogChanges);
                        break;
                    // Handle other VRChat event types here if needed
                    default:
                        _Logger.Debug($"Received unhandled VRChat event type: {vrChatEvent.VRChatEventType}");
                        break;
                }

            } catch (Exception ex)
            {
                _Logger.Error(ex, $"Error processing VRChat event of type {vrChatEvent.VRChatEventType}");
            }
        }

        public void OnNext(IInternalEvent internalEvent)
        {
            switch (internalEvent.InternalType)
            {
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

    #region World Instance Info Class
    public class WorldInstanceInfo
    {
        private string _instanceId = string.Empty;
        public string WorldId { get; set; } = string.Empty;
        public string WorldName { get; set; } = string.Empty;

        public string UserId { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string PrivateAccessType { get; set; } = string.Empty;

        public string InstanceId { get; set; } = string.Empty;
        public string GroupAccessType { get; set; } = string.Empty;
        public string GroupId { get; set; } = string.Empty;
        public string GroupName { get; set; } = string.Empty;
        public string Region { get; set; } = string.Empty;
        public bool AgeGated { get; set; }
        public DateTime StartDateTime { get; } = DateTime.Now;


        public WorldInstanceInfo(string worldId, string instanceId)
        {
            _instanceId = instanceId;
            WorldId = worldId;

            List<string> instanceParts = instanceId.Split('~').ToList();
            if (instanceParts.Count > 1)
            {
                foreach (string part in instanceParts)
                {
                    if (part.StartsWith("group("))
                    {
                        string value = part.Replace("group(", "").Replace(")", "");
                        GroupId = value;
                    }
                    else if (part.StartsWith("groupAccessType("))
                    {
                        string value = part.Replace("groupAccessType(", "").Replace(")", "");
                        GroupAccessType = value;
                    }
                    else if (part.StartsWith("region("))
                    {
                        string value = part.Replace("region(", "").Replace(")", "");
                        Region = value;
                    }
                    else if (part.StartsWith("ageGate"))
                    {
                        AgeGated = true;
                    }

                    else if (part.StartsWith("hidden("))
                    {
                        string value = part.Replace("hidden(", "").Replace(")", "");
                        UserId = value;
                        PrivateAccessType = "Friends+";
                    }
                    else if (part.StartsWith("friends("))
                    {
                        string value = part.Replace("friends(", "").Replace(")", "");
                        UserId = value;
                        PrivateAccessType = "Friends";
                    }
                    else if (part.StartsWith("private("))
                    {
                        string value = part.Replace("private(", "").Replace(")", "");
                        UserId = value;
                        PrivateAccessType = "Invite";
                    }
                    else if (part.StartsWith("canRequestInvite"))
                    {
                        PrivateAccessType = "Invite+";
                    }
                }
                InstanceId = instanceParts[0];
            }
            else
            {
                InstanceId = instanceId;
            }
        }

        public string ToInstanceId() 
        { 
            return _instanceId; 
        }

        public string ToStatusString()
        {
            StringBuilder sb = new StringBuilder();

            if(!string.IsNullOrEmpty(WorldName))
            {
                sb.Append($"{WorldName}");
            }
            else
            {
                sb.Append($"{WorldId}");
            }

            if( !string.IsNullOrEmpty(GroupName))
            {
                if( sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" Group: ({GroupName})");
            }

            if(!string.IsNullOrEmpty(GroupAccessType))
            {
                if (sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" Access: ({GroupAccessType})");
            }

            if (!string.IsNullOrEmpty(UserName))
            {
                if( sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" User: ({UserName})");
            }

            if (!string.IsNullOrEmpty(PrivateAccessType))
            {
                if (sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" Access: ({PrivateAccessType})");
            }

            if (!string.IsNullOrEmpty(Region))
            {
                if (sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" Region: ({Region})");
            }

            if ( AgeGated)
            {
                if( sb.Length > 0)
                {
                    sb.Append(" - ");
                }
                sb.Append($" Age-Gated");
            }

            return sb.ToString();
        }

    }
    #endregion

    #region Player and Event Classes
    public class PlayerEvent(PlayerEvent.EventType type, string eventDescription)
    {
        public enum EventType
        {
            Join,
            Leave,
            Sticker,
            Print,
            PenActivity,
            AvatarChange,
            Moderation,
            GroupWatch,
            ProfileWatch,
            AvatarWatch,
            AvatarLookup,
            Emoji,
            ModerationReport,
        }

        public DateTime EventTime { get; set; } = DateTime.Now;
        public EventType Type { get; set; } = type;
        public string EventDescription { get; set; } = eventDescription;
    }

    public class PlayerInventory(string inventoryId, string itemName, string itemUrl, string inventoryType, string aIEvaluation, string evaluatedText)
    {
        public string InventoryId { get; set; } = inventoryId;
        public string ItemName { get; set; } = itemName;
        public string ItemUrl { get; set; } = itemUrl;
        public string InventoryType { get; set; } = inventoryType;
        public string AIEvaluation { get; set; } = aIEvaluation;
        public string EvaluatedText { get; set; } = evaluatedText;

        public AlertDisplayItem AlertInfo { get; set; } = AIEvalutionEnumMapper.MapEnumToAlertDisplayItem(evaluatedText);
        public DateTime SpawnedAt { get; set; } = DateTime.Now;
    }

    public class PlayerPrint(string printId, string ownerId, DateTime createdAt, string printUrl, string authorName, string aiEvaluation, string aiClassification)
    {
        public string PrintId { get; set; } = printId;
        public string OwnerId { get; set; } = ownerId;
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public DateTime CreatedAt { get; set; } = createdAt;
        public string PrintUrl { get; set; } = printUrl;
        public string AIEvaluation { get; set; } = aiEvaluation;
        public string AIClass { get; set; } = aiClassification;
        public AlertDisplayItem AlertInfo { get; set; } = AIEvalutionEnumMapper.MapEnumToAlertDisplayItem(aiEvaluation);
        public string AuthorName { get; set; } = authorName;
    }

    public class AlertMessage(AlertClassEnum alertClass, AlertTypeEnum alertType, string color, string message, string? attachedNote = null)
    {
        public AlertClassEnum AlertClass { get; set; } = alertClass;
        public AlertTypeEnum AlertType { get; set; } = alertType;
        public string Color { get; set; } = color;
        public string Message { get; set; } = message;
        public string? AttachedNote { get; set; } = attachedNote;
        public DateTime Timestamp { get; set; } = DateTime.Now;
    }

    public class PlayerAvatar(string avatarName, string createdBy)
    {
        public string AvatarName { get; set; } = avatarName;
        public string? CreatedBy { get; set; } = createdBy;
    }

    public class Player(string userId, string displayName, WorldInstanceInfo session) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public string UserId { get; set; } = userId;
        public string DisplayName { get; set; } = displayName;
        public string AvatarName { get; set; } = "";
        public string AvatarId { get; set; } = "";
        public string PenActivity { get; set; } = "";
        public int NetworkId { get; set; }
        public DateTime InstanceStartTime { get; set; } = DateTime.Now;
        public DateTime? InstanceEndTime { get; set; }
        public List<PlayerEvent> Events { get; set; } = [];
        public List<PlayerInventory> Inventory { get; set; } = [];
        public WorldInstanceInfo Session { get; set; } = session;
        public string? LastStickerUrl { get; set; } = string.Empty;

        public Dictionary<string, PlayerPrint> PrintData = [];
        public string? UserBio { get; set; }
        public string? AIEval { get; set; }

        public List<AlertMessage> _AlertMessage = [];
        public string ProfileImage { get; set; } = string.Empty;
        public TrustClassEnum UserTrustClass { get; set; }

        public AgeVerificationEnum AgeVerified { get; set; }

        public bool IsSelected { get; set; } = false;

        public string AlertMessage
        {
            get
            {
                string message = "";

                _AlertMessage.Sort((p1, p2) =>
                {
                    int result = p1.AlertClass.CompareTo(p2.AlertClass);  // Ascending
                    if (result == 0)
                    {
                        result = p2.AlertType.CompareTo(p1.AlertType);    // Descending
                        if (result == 0)
                        {
                            result = p1.Timestamp.CompareTo(p2.Timestamp); // Ascending
                        }
                    }
                    return result;
                });

                var groupedAlerts = _AlertMessage.GroupBy(a => a.AlertClass);
                foreach (var group in groupedAlerts)
                {
                    message += $"[{group.Key}] ";

                    foreach (AlertMessage alert in group)
                    {
                        message += $"{alert.AlertType}: {alert.Message}; ";
                    }
                }

                message = message.TrimEnd(' ', ';');

                return message;
            }
        }

        /// <summary>
        /// Returns alert messages as display items with icons for use in UI
        /// </summary>
        public List<AlertDisplayItem> AlertMessages
        {
            get
            {
                List<AlertDisplayItem> displayItems = [];

                _AlertMessage.Sort((p1, p2) =>
                {
                    int result = p1.AlertClass.CompareTo(p2.AlertClass);
                    if (result == 0)
                    {
                        result = p1.AlertType.CompareTo(p2.AlertType);
                        if (result == 0)
                        {
                            result = p1.Timestamp.CompareTo(p2.Timestamp);
                        }
                    }
                    return result;
                });

                var groupedAlerts = _AlertMessage.GroupBy(a => a.AlertType);
                foreach (var group in groupedAlerts)
                {
                    // Add AlertClass icon
                    displayItems.Add( AlertTypeEnumMapper.MapEnumToAlertDisplayItem(group.Key));

                    foreach (AlertMessage alert in group)
                    {
                        // Add AlertType icon with message
                        AlertDisplayItem item = AlertClassEnumMapper.MapEnumToAlertDisplayItem(alert.AlertClass);
                        item.Description = $"{alert.Message}";
                        item.AttachedNote = alert.AttachedNote;
                        displayItems.Add(item);
                    }
                }

                return displayItems;
            }
        }

        public string AlertColor { get; private set; } = "None";

        public AlertTypeEnum MaxAlertType { get; private set; } = AlertTypeEnum.None;

        private DateOnly? _dateJoined;
        public DateOnly? DateJoined
        {
            get => _dateJoined;
            set
            {
                if (_dateJoined != value)
                {
                    _dateJoined = value;
                    OnPropertyChanged(nameof(DateJoined));
                    OnPropertyChanged(nameof(ProfileElapsedTime));
                }
            }
        }

        public string ProfileElapsedTime
        {
            get
            {
                try
                {
                    DateTime joinDate = DateTime.Parse(_dateJoined.ToString() ?? new DateTime().ToString());
                    TimeSpan elapsed = DateTime.Now - joinDate;

                    // If >= 1 year, show years
                    if (elapsed.TotalDays >= 365)
                    {
                        double years = elapsed.TotalDays / 365.25; // Account for leap years
                        return $"{years:F1}Y";
                    }
                    else if (elapsed.TotalDays >= 30)
                    {
                        double months = elapsed.TotalDays / 30.44; // Average days per month
                        return $"{months:F1}M";
                    }
                    else if (elapsed.TotalDays >= 7)
                    {
                        double weeks = elapsed.TotalDays / 7;
                        return $"{weeks:F1}W";
                    }
                    else if (elapsed.TotalDays >= 1)
                    {
                        double days = elapsed.TotalDays;
                        return $"{days:F1}D";
                    }
                    else if (elapsed.TotalDays < 1)
                    {
                        //double hours = elapsed.Hours;
                        //return $"{hours:F1}H";
                        return "< day";
                    }
                }
                catch
                {
                    return "N/A";
                }

                return "N/A";
            }
        }


        // This goes away with the new alert system, but for now it is used to track if any of the watch types are active for a player
        public bool IsWatched
        {
            get
            {
                if (_AlertMessage.Count > 0)
                {
                    return true;
                }

                return false;
            }
        }


        private bool _isFriend = false;
        public bool IsFriend
        {
            get
            {
                return _isFriend;
            }
            set
            {
                if (value == true)
                {
                    AlertColor = "Friend";
                }
                _isFriend = value;
            }
        }

        public void AddAlertMessage(AlertClassEnum alertClass, AlertTypeEnum alertType, string message, string? attachedNote = null)
        {
            string alertColor = PlayerManager.GetAlertColor(alertClass, alertType);
            AlertMessage newAlert = new(alertClass, alertType, alertColor, message, attachedNote);
            _AlertMessage.Add(newAlert);

            foreach (AlertMessage alert in _AlertMessage)
            {
                if (alert.AlertType > MaxAlertType)
                {
                    MaxAlertType = alert.AlertType;
                    if (_isFriend == false)
                    {
                        AlertColor = alert.Color;
                    }
                }
            }
        }

        public void AddEvent(PlayerEvent playerEvent)
        {
            Events.Add(playerEvent);
        }

        public override string ToString()
        {
            return ToString(false);
        }

        public string ToString(bool full)
        {
            StringBuilder sb = new();
            sb.AppendLine($"DisplayName: {DisplayName}");
            sb.AppendLine($"UserId: {UserId}");
            string _avatarName = !string.IsNullOrWhiteSpace(AvatarId) ? $"{AvatarName} ({AvatarId})" : AvatarName;
            sb.AppendLine($"Current Avatar Name: {(string.IsNullOrEmpty(_avatarName) ? string.Empty : _avatarName)}");
            if (!string.IsNullOrEmpty(LastStickerUrl))
            {
                sb.AppendLine($"Last Sticker: {(string.IsNullOrEmpty(LastStickerUrl) ? string.Empty : LastStickerUrl)}");
            }
            if (!string.IsNullOrEmpty(PenActivity))
            {
                sb.AppendLine($"Last Pen Activity: {(string.IsNullOrEmpty(PenActivity) ? string.Empty : PenActivity)}");
            }
            sb.AppendLine($"InstanceStart: {InstanceStartTime:u}");
            sb.AppendLine($"InstanceEnd: {(InstanceEndTime.HasValue ? InstanceEndTime.Value.ToString("u") : string.Empty)}");
            sb.AppendLine($"WorldId: {Session.WorldId}");
            sb.AppendLine($"InstanceId: {Session.ToInstanceId()}");
            sb.AppendLine($"Instance Details: {Session.ToStatusString()}");

            if (PrintData != null && PrintData.Count > 0)
            {
                sb.AppendLine("Events:");
                foreach (var ev in PrintData.Values)
                {
                    sb.AppendLine($"  - {ev.CreatedAt:u} {ev.PrintId} {ev.AuthorName} {ev.AIEvaluation}");
                }
            }

            if (Events != null && Events.Count > 0)
            {
                sb.AppendLine("Events:");
                foreach (var ev in Events)
                {
                    sb.AppendLine($"  - {ev.EventTime:u} {ev.Type} {ev.EventDescription}");
                }
            }

            if (full && UserBio != null && UserBio.Length > 0)
            {
                sb.AppendLine(new string('-', 50));

                sb.AppendLine("Player Profile At Join:");
                sb.AppendLine(UserBio);
            }

            return sb.ToString();
        }

        public string ToHTML(bool full)
        {
            StringBuilder sb = new();
            sb.AppendLine($"<dt>DisplayName:</dt><dd>{DisplayName}</dd>");
            sb.AppendLine($"<dt>UserId:</dt><dd>{UserId}</dd>");
            string _avatarName = !string.IsNullOrWhiteSpace(AvatarId) ? $"{AvatarName} ({AvatarId})" : AvatarName;
            sb.AppendLine($"<dt>Current Avatar Name:</dt><dd>{(string.IsNullOrEmpty(_avatarName) ? string.Empty : _avatarName)}</dd>");
            if (!string.IsNullOrEmpty(LastStickerUrl))
            {
                sb.AppendLine($"<dt>Last Sticker:</dt><dd>{(string.IsNullOrEmpty(LastStickerUrl) ? string.Empty : LastStickerUrl)}</dd>");
            }
            if (!string.IsNullOrEmpty(PenActivity))
            {
                sb.AppendLine($"<dt>Last Pen Activity:</dt><dd>{(string.IsNullOrEmpty(PenActivity) ? string.Empty : PenActivity)}</dd>");
            }
            sb.AppendLine($"<dt>InstanceStart:</dt><dd>{InstanceStartTime:u}</dd>");
            sb.AppendLine($"<dt>InstanceEnd:</dt><dd>{(InstanceEndTime.HasValue ? InstanceEndTime.Value.ToString("u") : string.Empty)}</dd>");
            sb.AppendLine($"<dt>WorldId:</dt><dd>{Session.WorldId}</dd>");
            sb.AppendLine($"<dt>InstanceId:</dt><dd>{Session.ToInstanceId()}</dd>");
            sb.AppendLine($"<dt>Instance Details:</dt><dd>{Session.ToStatusString()}</dd>");

            if (PrintData != null && PrintData.Count > 0)
            {
                sb.AppendLine("<dt>Events:</dt>");
                foreach (var ev in PrintData.Values)
                {
                    sb.AppendLine($"<dd>  - {ev.CreatedAt:u} {ev.PrintId} {ev.AuthorName} {ev.AIEvaluation}</dd>");
                }
            }

            if (Events != null && Events.Count > 0)
            {
                sb.AppendLine("<dt>Events:</dt>");
                foreach (var ev in Events)
                {
                    sb.AppendLine($"<dd>  - {ev.EventTime:u} {ev.Type} {ev.EventDescription}</dd>");
                }
            }

            if (full && UserBio != null && UserBio.Length > 0)
            {
                sb.AppendLine("<dt>Player Profile At Join:</dt>");
                sb.AppendLine("<dd>");
                sb.AppendLine(UserBio);
                sb.AppendLine("</dd>");
            }

            return sb.ToString();
        }

        public string ToReportString()
        {
            StringBuilder sb = new();
            sb.AppendLine($"DisplayName: {DisplayName}");
            sb.AppendLine($"UserId: {UserId}");
            string _avatarName = !string.IsNullOrWhiteSpace(AvatarId) ? $"{AvatarName} ({AvatarId})" : AvatarName;
            sb.AppendLine($"Last Avatar Name: {(string.IsNullOrEmpty(_avatarName) ? string.Empty : _avatarName)}");
            if (!string.IsNullOrEmpty(LastStickerUrl))
            {
                sb.AppendLine($"Last Sticker: {(string.IsNullOrEmpty(LastStickerUrl) ? string.Empty : LastStickerUrl)}");
            }
            sb.AppendLine($"InstanceStart: {InstanceStartTime:u}");
            sb.AppendLine($"InstanceEnd: {(InstanceEndTime.HasValue ? InstanceEndTime.Value.ToString("u") : string.Empty)}");
            sb.AppendLine($"WorldId: {Session.WorldId}");
            sb.AppendLine($"InstanceId: {Session.ToInstanceId()}");
            sb.AppendLine($"Instance Details: {Session.ToStatusString()}");
            sb.AppendLine($"Alerts: {AlertMessages.Count} - {AlertMessage}");
            sb.AppendLine($"\r\n");
            if( AIEval != null && AIEval.Length > 0)
            {
                sb.AppendLine($"{AIEval}");
            }

            return sb.ToString();

        }
    }

    public class PlayerChangedEventArgs(PlayerChangedEventArgs.ChangeType type, Player player) : EventArgs
    {
        public enum ChangeType
        {
            Added,
            Updated,
            Removed,
            Cleared,
            Selected,
            Deselected
        }

        public ChangeType Type { get; } = type;
        public Player Player { get; } = player;
    }

    public class PlayerSelectedEventArgs(PlayerSelectedEventArgs.ChangeType type, Player player) : EventArgs
    {
        public enum ChangeType
        {
            Selected,
            Cleared
        }

        public ChangeType Type { get; } = type;
        public Player Player { get; } = player;
    }
    #endregion
}

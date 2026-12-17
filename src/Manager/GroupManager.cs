using ConcurrentPriorityQueue.Core;
using Microsoft.Win32;
using NLog;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Tailgrab.Clients.Github;
using Tailgrab.Clients.Ollama;
using Tailgrab.Clients.XSOverlay;
using Tailgrab.Common;
using Tailgrab.Models;
using Tailgrab.PlayerManagement;
using Tailgrab.PlayerManagement.Views;
using VRChat.API.Client;
using VRChat.API.Model;
using static Tailgrab.Clients.VRChat.VRChatClient;

namespace Tailgrab.Manager
{
    public class GroupManager
    {
        protected static readonly Logger logger = LogManager.GetCurrentClassLogger();
        private readonly HttpClient _httpClient;
        private static ServiceRegistry? serviceRegistry;
        private ConcurrentPriorityQueue<IHavePriority<int>, int> groupPriorityQueue = new();
        private int gistRecordCount = 0;
        private int gistProcessedCount = 0;

        [SetsRequiredMembers]
        public GroupManager(ServiceRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry), "ServiceRegistry parameter cannot be null.");
            }
            serviceRegistry = registry;
            _httpClient = new HttpClient();
            _ = Task.Run(() => GroupCheckTask(groupPriorityQueue, serviceRegistry));
        }

        #region User Group Membership Evaluation
        public void CheckUserGroups(string userId)
        {
            logger.Debug($"Checking user user with AI : {userId}");

            try
            {
                QueuedProcess process = new()
                {
                    UserId = userId,
                    Priority = 10
                };

                if (!IsUserProfileInQueue(process.UserId))
                {
                    UpdateQueuedProcessWithPlayer(process);
                    groupPriorityQueue.Enqueue(process);
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"Error fetching user groups for userId: {userId}");

            }
        }

        private bool IsUserProfileInQueue(string userId)
        {
            return groupPriorityQueue.Any(item => ((QueuedProcess)item).UserId == userId);
        }

        public void ClearQueue()
        {
            while (true)
            {
                if (groupPriorityQueue.Count == 0)
                {
                    break;
                }
                groupPriorityQueue.Dequeue();
            }
        }


        private async void UpdateQueuedProcessWithPlayer(QueuedProcess item)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return;
            }

            VRChatUserProfileEntry? userProfile = await serviceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(item.UserId);
            string? accountThumbnailUrl = !string.IsNullOrEmpty(userProfile?.ProfileIconUrl) ? userProfile.ProfileIconUrl : userProfile?.ProfileBannerUrl;
            if (userProfile != null)
            {
                item.IsFriend = userProfile.IsFriend;
                item.UserBio = userProfile.ProfileTextFormated;
                item.ProfileUrl = accountThumbnailUrl;
                item.UserTrustClass = TrustClassEnumMapper.MapTagsToEnum(userProfile.Tags);
                if (userProfile.AgeVerified)
                    item.AgeVerification = AgeVerificationEnumMapper.MapAgeVerificationStatusToEnum(userProfile.AgeVerificationStatus);
            }
        }

        public static async Task GroupCheckTask(ConcurrentPriorityQueue<IHavePriority<int>, int> priorityQueue, ServiceRegistry serviceRegistry)
        {
            logger.Info($"Group Queue Running");
            while (true)
            {
                // Process items from the priority queue
                while (true)
                {
                    var result = priorityQueue.Dequeue();
                    if (result.IsSuccess)
                    {
                        if (result.Value is QueuedProcess item && item.UserId != null)
                        {
                            await EvaluateItemGroups(priorityQueue, serviceRegistry, item);
                            continue;
                        }
                    }
                    else
                    {
                        // No more items to process
                        break;
                    }

                    // Wait for a short period before getting next record
                    await Task.Delay(1000);
                }

                // Wait for a short period before checking the queue again
                await Task.Delay(10000);
            }
        }

        private static async Task<bool> EvaluateItemGroups(ConcurrentPriorityQueue<IHavePriority<int>, int> priorityQueue, ServiceRegistry serviceRegistry, QueuedProcess item)
        {
            try
            {
                TailgrabDBContext dBContext = serviceRegistry.GetDBContext();

                VRChatUserProfileEntry? userProfile = await serviceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(item.UserId);
                if( userProfile == null)
                {
                    logger.Warn($"User profile for userId: {item.UserId} not found in cache.");
                    return false;
                }

                await GetUserGroupInformation(serviceRegistry, dBContext, userProfile.GroupMemberships, item);
                await GetUserModerations(item);
                UpdatePlayerWithEvaluation(item);
                PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, userProfile.DisplayName);
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"Error fetching user user for userId: {item.UserId}");
            }

            return true;
        }

        private async static Task<bool> GetUserGroupInformation(ServiceRegistry serviceRegistry, TailgrabDBContext dBContext, List<LimitedUserGroups> userGroups, QueuedProcess item)
        {
            bool saveGroups = ConfigStore.GetStoredKeyBool(CommonConst.Registry_Discovered_Group_Caching, true);
            logger.Debug($"Processing User Group subscription for userId: {item.UserId}");
            Player? player = PlayerManager.GetPlayerByUserId(item.UserId ?? string.Empty);
            if (player != null)
            {
                AlertTypeEnum maxAlertType = AlertTypeEnum.None;
                string groupNames = string.Empty;
                foreach (LimitedUserGroups group in userGroups)
                {
                    GroupInfo? groupInfo = dBContext.GroupInfos.Find(group.GroupId);
                    if (groupInfo == null)
                    {
                        groupInfo = SaveGroupInfo(dBContext, saveGroups, group);
                    }
                    else
                    {
                        groupNames += UpdateGroupInfo(dBContext, item, ref player, ref maxAlertType, group, groupInfo);
                    }
                }

                if (player != null && player.IsWatched)
                {
                    OverlayManager overlay = serviceRegistry.GetXSOverlay();
                    Image? groupAlert = null;
                    await overlay.SendNotification(
                        maxAlertType, 
                        "<b>Group Watch Alert</b>", 
                        $"<b>{player.DisplayName}</b> has group membership alerts:\r\n{groupNames}", 
                        groupAlert);
                    SoundManager? soundManager = serviceRegistry.GetSoundManager();
                    soundManager?.PlayAlertSound(CommonConst.Group_Alert_Key, maxAlertType);
                    return true;
                }
            }
            return false;
        }

        private async static Task<bool> GetUserModerations(QueuedProcess item)
        {
            if (serviceRegistry == null)
            {
                throw new InvalidOperationException("ServiceRegistry is not initialized.");
            }

            bool userModerations = false;
            logger.Debug($"Processing User Group subscription for userId: {item.UserId}");
            Player? player = PlayerManager.GetPlayerByUserId(item.UserId ?? string.Empty);

            if (player != null)
            {
                List<ModerationInfo> moderationReports = await serviceRegistry.GetModerationManager().GetModerationReportsByUserId(item.UserId ?? string.Empty);
                if (moderationReports.Count != 0)
                {
                    userModerations = true;
                    foreach (ModerationInfo report in moderationReports)
                    {
                        player = PlayerManager.AddPlayerEventByUserId(item.UserId ?? string.Empty, PlayerEvent.EventType.AvatarWatch, $"Had Past Moderations : {report.Id} - {report.ContentType} for \"{report.ContentName}\"");
                    }
                    player?.AddAlertMessage(AlertClassEnum.Moderation, AlertTypeEnum.Nuisance, "Past Moderations");
                }
            }

            return userModerations;
        }


        private static string UpdateGroupInfo(TailgrabDBContext dBContext, QueuedProcess item, ref Player? player, 
            ref AlertTypeEnum maxAlertType, LimitedUserGroups group, GroupInfo groupInfo)
        {
            // We will update the group name on each lookup in case it changes, but not reset the alert level as that is user defined
            groupInfo.GroupName = group.Name;
            dBContext.GroupInfos.Update(groupInfo);
            dBContext.SaveChanges();

            if (groupInfo.AlertType > AlertTypeEnum.None)
            {
                player = PlayerManager.AddPlayerEventByUserId(item.UserId ?? string.Empty, PlayerEvent.EventType.GroupWatch, $"User is member of group: {groupInfo.GroupName} with alert level {groupInfo.AlertType}");
                if( !string.IsNullOrWhiteSpace(groupInfo.WatchNotes))
                {
                    player = PlayerManager.AddPlayerEventByUserId(item.UserId ?? string.Empty, PlayerEvent.EventType.GroupWatch, $"Group Note : {groupInfo.WatchNotes}");
                }

                player?.AddAlertMessage(AlertClassEnum.Group, groupInfo.AlertType, groupInfo.GroupName, 
                    !string.IsNullOrWhiteSpace(groupInfo.WatchNotes) ? groupInfo.WatchNotes : null);
                maxAlertType = maxAlertType < groupInfo.AlertType ? groupInfo.AlertType : maxAlertType;
                return groupInfo.GroupName + "<br>";
            }

            return string.Empty;
        }

        private static GroupInfo SaveGroupInfo(TailgrabDBContext dBContext, bool saveGroups, LimitedUserGroups group)
        {
            GroupInfo groupInfo = new()
            {
                GroupId = group.GroupId,
                GroupName = group.Name,
                AlertType = AlertTypeEnum.None,
                WatchEnabled = false,
                WatchSource = AvatarWatchSourceEnum.Unknown,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            if (saveGroups)
            {
                dBContext.GroupInfos.Add(groupInfo);
                dBContext.SaveChanges();
            }

            return groupInfo;
        }

        private static void UpdatePlayerWithEvaluation(QueuedProcess item)
        {
            Player? player = PlayerManager.GetPlayerByUserId(item.UserId ?? string.Empty);
            if (player != null)
            {
                player.UserBio = item.UserBio;
                player.IsFriend = item.IsFriend;
                player.ProfileImage = item.ProfileUrl ?? player.ProfileImage;
                player.UserTrustClass = item.UserTrustClass;
                player.AgeVerified = item.AgeVerification;

                PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
            }
        }
        #endregion

        #region User Group Membership Overlay
        public async Task<List<UserGroupViewModel>> LoadUserGroupsAsync(string userId)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return new List<UserGroupViewModel>();
            }

            var groupViewModels = new List<UserGroupViewModel>();

            try
            {
                Tailgrab.Clients.VRChat.VRChatClient vrcClient = serviceRegistry.GetVRChatAPIClient();
                VRChatUserProfileEntry? userProfile = await vrcClient.GetCachedUserProfileAsync(userId);

                // Fetch groups from API on background thread
                if(userProfile == null)
                {
                    logger.Warn($"User profile for userId: {userId} not found in cache.");
                    return groupViewModels;
                }

                List<LimitedUserGroups> usersLimitedGroups = userProfile.GroupMemberships ?? new List<LimitedUserGroups>();
                logger.Info($"Fetched {usersLimitedGroups?.Count ?? 0} groups for user {userId}");

                if (usersLimitedGroups == null || usersLimitedGroups.Count == 0)
                {
                    logger.Info($"No groups found for user {userId}");
                    return groupViewModels;
                }


                // Fetch DB data on background thread
                List<GroupInfoDTO> dbGroupDataList = await FindMatchingWatchGroupInfo(usersLimitedGroups);

                // Create view models on UI thread (required for WPF Brush creation in UpdateAlertColors)
                foreach (var group in usersLimitedGroups)
                {
                    try
                    {
                        UserGroupViewModel? item = await BuildUserGroupViewItem(userId, group, dbGroupDataList);
                        if (item != null)
                        {
                            groupViewModels.Add(item);
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.Error(ex, $"Error processing group {group.Id} for user {userId}");
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, $"Error loading user groups for {userId}");
                throw;
            }

            return [.. groupViewModels
                .OrderByDescending(g => g.IsOwnedByUser)
                .ThenByDescending(g => g.AlertType)
                .ThenBy(g => g.Name)];
        }

        private async Task<List<GroupInfoDTO>> FindMatchingWatchGroupInfo(List<LimitedUserGroups> groupList)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return new List<GroupInfoDTO>();
            }

            List<GroupInfoDTO> matchingGroups = new List<GroupInfoDTO>();
            // Fetch DB data on background thread
            TailgrabDBContext dbContext = serviceRegistry.GetDBContext();
            foreach (var group in groupList)
            {
                GroupInfo? existingGroup = dbContext.GroupInfos.Find(group.GroupId);
                GroupInfoDTO groupInfoDTO = new(group.GroupId ?? string.Empty,
                    existingGroup?.AlertType ?? AlertTypeEnum.None,
                    existingGroup != null
                );
                matchingGroups.Add(groupInfoDTO);
            }
            return matchingGroups;
        }

        private async Task<UserGroupViewModel?> BuildUserGroupViewItem(string ownerId, LimitedUserGroups group, List<GroupInfoDTO> dbGroup)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return null;
            }

            Tailgrab.Clients.VRChat.VRChatClient vrcClient = serviceRegistry.GetVRChatAPIClient();
            Result<Group?> fullGroupResult = await Task.Run(() => vrcClient.GetGroupById(group.GroupId));
            Group? fullGroup = fullGroupResult.Value;

            UserGroupViewModel item = new()
            {
                GroupId = group.GroupId ?? string.Empty,
                Name = group.Name ?? string.Empty,
                BannerUrl = group.BannerUrl ?? "https://assets.vrchat.com/www/groups/default_banner.png",
                IconUrl = group.IconUrl ?? "https://assets.vrchat.com/www/groups/default_banner.png",
                ShortCode = $"{group.ShortCode}.{group.Discriminator}",
                Description = fullGroup?.Description ?? string.Empty,
                Rules = fullGroup?.Rules ?? string.Empty,
                JoinState = fullGroup?.JoinState.ToString() ?? "N/A",
                MemberCount = fullGroup?.MemberCount ?? 0,
                OwnerId = fullGroup?.OwnerId ?? string.Empty,
                IsOwnedByUser = fullGroup?.OwnerId == ownerId
            };

            // Apply DB data
            GroupInfoDTO? watchedItem = dbGroup.FirstOrDefault(d => d.GroupId == item.GroupId);
            item.ExistsInDatabase = watchedItem?.Exists ?? false;
            item.AlertType = watchedItem?.AlertType ?? AlertTypeEnum.None;
            item.DatabaseAlertType = watchedItem?.AlertType ?? AlertTypeEnum.None;

            item.UpdateAlertColors();

            return item;
        }

        public UpdateGroupInfoResult InsertUpdateGroupInfo(UserGroupViewModel vm)
        {
            UpdateGroupInfoResult result = new(false, string.Empty);

            if (serviceRegistry == null)
            {
                result.Success = false;
                result.Message = "ServiceRegistry is not initialized.";
                logger.Warn(result.Message);

                return result;
            }
            try
            {
                var dbContext = serviceRegistry.GetDBContext();

                // Check if already exists
                var existingGroupInfo = dbContext.GroupInfos.Find(vm.GroupId);

                if (existingGroupInfo != null)
                {
                    // Update existing record
                    existingGroupInfo.AlertType = vm.AlertType;
                    existingGroupInfo.WatchEnabled = vm.AlertType > AlertTypeEnum.None;
                    existingGroupInfo.WatchSource = AvatarWatchSourceEnum.Manager;
                    existingGroupInfo.UpdatedAt = DateTime.UtcNow;

                    dbContext.GroupInfos.Update(existingGroupInfo);
                    dbContext.SaveChanges();

                    result.Message = $"Updated group {vm.GroupId} ({vm.Name}) with alert type {vm.AlertType}";
                }
                else
                {
                    // Create new group info record
                    var newGroupInfo = new GroupInfo()
                    {
                        GroupId = vm.GroupId,
                        GroupName = vm.Name,
                        AlertType = vm.AlertType,
                        WatchEnabled = vm.AlertType > AlertTypeEnum.None,
                        WatchSource = AvatarWatchSourceEnum.Manager,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    };

                    dbContext.GroupInfos.Add(newGroupInfo);
                    dbContext.SaveChanges();
                    result.Message = $"Added group {vm.GroupId} ({vm.Name}) with alert type {vm.AlertType}";
                }
            }
            catch (Exception ex)
            {
                result.Message = $"Error updating alert type for Group ID {vm.GroupId}";
                logger.Error(ex, result.Message);
                return result;
            }

            result.Success = true;
            logger.Info(result.Message);

            return result;
        }
        #endregion

        #region Group GIST Moderation 
        public string GetQueueSize()
        {
            if (gistRecordCount > 0)
            {
                string gistProcessing = Utility.I18NString("UI.StatusBar.GroupGISTProcessing");
                string gistProcessingOf = Utility.I18NString("UI.StatusBar.GroupGISTProcessingOf");
                int percentComplete = (int)((double)gistProcessedCount / gistRecordCount * 100);
                return $"{gistProcessing} {gistProcessedCount} {gistProcessingOf} {gistRecordCount} ({percentComplete}%)";
            }

            return string.Empty;
        }

        /// <summary>
        /// Downloads a GIST content file, verifies its checksum against registry, 
        /// and processes AvatarIds if the file is new or changed.
        /// </summary>
        /// <param name="gistUrl">The URL of the GIST raw content to download</param>
        /// <returns>True if processing was successful, false otherwise</returns>
        public async Task<bool> ProcessGroupGistList(string? tempUrl, bool ignoreChecksum)
        {
            string? gistUrl = string.Empty;
            string? gistId = ConfigStore.GetStoredKeyString(CommonConst.Registry_Github_Gist_ID);

            if (!string.IsNullOrWhiteSpace(tempUrl))
            {
                gistUrl = tempUrl;
            }
            else
            {
                if (ConfigStore.GetStoredKeyBool(CommonConst.Registry_Github_Use_Automation, false) == true &&
                 !string.IsNullOrEmpty(gistId))
                {
                    gistUrl = await GithubClient.GetGistFileUrl(gistId, "Groups-V120.csv");
                    if (!string.IsNullOrWhiteSpace(gistUrl))
                    {
                        logger.Info($"Using GIST URL from GitHub Automation (Groups-V120.csv): {gistUrl}");
                    }
                    else
                    {
                        gistUrl = await GithubClient.GetGistFileUrl(gistId, "Groups.csv");
                        logger.Info($"Using GIST URL from GitHub Automation (Groups.csv fallback): {gistUrl}");
                    }
                }
                else
                {
                    gistUrl = GetStoredUri();
                    logger.Info($"Using GIST URL from stored URI: {gistUrl}");
                }
            }

            if (string.IsNullOrWhiteSpace(gistUrl))
            {
                logger.Error("Group GIST URL passed was empty, cannot update.");
                return false;
            }

            try
            {
                logger.Info($"Downloading GIST content from: {gistUrl}");
                // Download the GIST content
                string gistContent = await DownloadGistContentAsync(gistUrl);

                if (string.IsNullOrEmpty(gistContent))
                {
                    logger.Warn("Downloaded GIST content is empty.");
                    return false;
                }

                logger.Info($"Downloaded GIST content length (bytes): {gistContent.Length}");

                // Calculate MD5 checksum of the downloaded content
                string currentChecksum = CalculateMD5Checksum(gistContent);
                logger.Info($"Downloaded GIST content calculated checksum: {currentChecksum}");

                if (ignoreChecksum == false)
                {
                    // Get the stored checksum from registry
                    string? storedChecksum = GetStoredChecksum();

                    // Compare checksums
                    if (storedChecksum != null && storedChecksum.Equals(currentChecksum, StringComparison.OrdinalIgnoreCase))
                    {
                        logger.Info("GIST content has not changed (checksum match). Skipping processing.");
                        return true;
                    }

                    logger.Info("GIST content is new or has changed. Processing Group IDs...");
                }

                // Process the file line by line
                int processedCount = await ProcessGroupListData(gistContent);  //await ProcessGroupIdsAsync(gistContent);
                logger.Info($"Processed {processedCount} Group IDs from GIST.");

                // Save the new checksum to registry
                SaveChecksum(currentChecksum);
                logger.Info("Checksum saved to registry.");

                return true;
            }
            catch (HttpRequestException ex)
            {
                logger.Error(ex, $"Failed to download GIST content from {gistUrl}");
                return false;
            }
            catch (Exception ex)
            {
                logger.Error(ex, "An error occurred while processing GIST BOS list.");
                return false;
            }
        }

        private async Task<string> DownloadGistContentAsync(string url)
        {
            HttpResponseMessage response = await _httpClient.GetAsync(url);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync();
        }

        private string CalculateMD5Checksum(string content)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] inputBytes = Encoding.UTF8.GetBytes(content);
                byte[] hashBytes = md5.ComputeHash(inputBytes);

                StringBuilder sb = new StringBuilder();
                foreach (byte b in hashBytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private string? GetStoredChecksum()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(Common.CommonConst.ConfigRegistryPath))
                {
                    if (key == null)
                    {
                        logger.Debug("Registry key does not exist. No stored checksum found.");
                        return null;
                    }

                    string? value = key.GetValue(Common.CommonConst.Registry_Group_Checksum) as string;
                    if (string.IsNullOrEmpty(value))
                    {
                        logger.Debug("No checksum stored in registry.");
                        return null;
                    }

                    return value;
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to read checksum from registry.");
                return null;
            }
        }

        private string? GetStoredUri()
        {
            try
            {
                using (RegistryKey? key = Registry.CurrentUser.OpenSubKey(Common.CommonConst.ConfigRegistryPath))
                {
                    if (key == null)
                    {
                        logger.Debug("Registry key does not exist. No stored URI");
                        return null;
                    }

                    string? value = key.GetValue(Common.CommonConst.Registry_Group_Gist) as string;
                    if (string.IsNullOrEmpty(value))
                    {
                        logger.Debug("No Avatar GIST Uri stored in registry.");
                        return null;
                    }

                    return value;
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to read Avatar GIST Uri from registry.");
                return null;
            }
        }

        private void SaveChecksum(string checksum)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Common.CommonConst.ConfigRegistryPath))
                {
                    key.SetValue(Common.CommonConst.Registry_Group_Checksum, checksum, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to save checksum to registry.");
            }
        }

        private async Task<int> ProcessGroupListData(string gistContent)
        {
            List<GroupImportItem> importList = new List<GroupImportItem>();
            using (System.IO.StringReader reader = new System.IO.StringReader(gistContent))
            {
                string? line;
                int lineNumber = 0;
                while ((line = await reader.ReadLineAsync()) != null)
                {
                    lineNumber++;
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    if (lineNumber == 1 && (line.Contains("GroupId", StringComparison.OrdinalIgnoreCase) || line.StartsWith("Id,", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    GroupImportItem? item = ProcessGroupLineItem(line, lineNumber);
                    if (item != null)
                    {
                        importList.Add(item);
                    }
                }

                logger.Info($"Total valid GroupImportItems parsed: {importList.Count}");
            }

            return await ProcessGroupListData(importList);
        }

        private GroupImportItem? ProcessGroupLineItem(string line, int lineNumber)
        {
            // Split by whitespace or comma to get the first column
            string pattern = @",(?=(?:[^""]*""[^""]*"")*[^""]*$)";
            string[] columns = System.Text.RegularExpressions.Regex.Split(line, pattern);
            if (columns.Length < 3)
            {
                logger.Warn($"Line {lineNumber}: Expected at least 3 columns (GroupId, GroupName, AlertType), but got {columns.Length}. Skipping line.");
                logger.Warn(line);
                return null;
            }
            string groupId = columns[0].Trim().Trim('"');
            string groupName = columns[1].Trim().Trim('"');
            string groupAlert = columns[2].Trim().Trim('"');
            string operationRaw = columns.Length > 3 ? columns[3].Trim().Trim('"') : "Upsert";
            string sourceRaw = columns.Length > 4 ? columns[4].Trim().Trim('"') : "Gist";
            string notes = columns.Length > 5 ? columns[5].Trim().Trim('"') : string.Empty;

            if (lineNumber == 1 && (groupId.Equals("GroupId", StringComparison.OrdinalIgnoreCase) || groupId.Equals("Id", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(groupId))
            {
                logger.Warn($"Line {lineNumber}: Empty Group ID, skipping.");
                logger.Warn(line);
                return null;
            }

            AlertTypeEnum alertType = AlertTypeEnum.None;
            if (!Enum.TryParse<AlertTypeEnum>(groupAlert, out alertType))
            {
                logger.Warn($"Line {lineNumber}: Invalid AlertType '{groupAlert}' for Group ID '{groupId}', defaulting to None.");
            }

            GroupFeedOperation operation = GroupFeedOperation.Upsert;
            if (!string.IsNullOrWhiteSpace(operationRaw) && operationRaw.Equals("Remove", StringComparison.OrdinalIgnoreCase))
            {
                operation = GroupFeedOperation.Remove;
            }

            AvatarWatchSourceEnum source = AvatarWatchSourceEnumMapper.MapStringToEnum(sourceRaw);
            if (source == AvatarWatchSourceEnum.Unknown)
            {
                source = AvatarWatchSourceEnum.Gist;
            }

            return new GroupImportItem(lineNumber, groupId, groupName, alertType, operation, source, notes);
        }

        private async Task<int> ProcessGroupListData(List<GroupImportItem> importList)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return 0;
            }

            gistRecordCount = importList.Count();
            gistProcessedCount = 0;
            int processedCount = 0;
            DateTime nowUtc = DateTime.UtcNow;
            foreach (GroupImportItem item in importList)
            {
                logger.Debug($"Line {item.LineNumber}: Processing {item.ToString()}");
                try
                {
                    // Fetch/Refresh the GroupInfo from VRC
                    GroupInfo? groupInfo = await AddUpdateGroupFromVRC(item.GroupId);
                    if (groupInfo == null)
                    {
                        logger.Debug($"Line {item.LineNumber}: Group ID '{item.GroupId}' not found, skipping.");
                        continue;
                    }

                    if (item.Operation == GroupFeedOperation.Remove)
                    {
                        bool hadChanges = groupInfo.WatchEnabled ||
                                          groupInfo.AlertType != AlertTypeEnum.None ||
                                          groupInfo.WatchSource != item.Source;

                        groupInfo.WatchEnabled = false;
                        groupInfo.AlertType = AlertTypeEnum.None;
                        groupInfo.WatchRemovedAt = nowUtc;
                        groupInfo.WatchRemovedBy = "GistRemove";
                        groupInfo.WatchLastSeenInFeedAt = nowUtc;
                        groupInfo.WatchSource = item.Source;
                        if (!string.IsNullOrWhiteSpace(item.Notes))
                        {
                            groupInfo.WatchNotes = item.Notes;
                        }
                        groupInfo.UpdatedAt = nowUtc;

                        if (hadChanges)
                        {
                            processedCount++;
                        }
                        logger.Debug($"Line {item.LineNumber}: Removed Group ID '{item.GroupId}' from managed watch list.");
                    }
                    else
                    {
                        bool hadChanges =
                            !string.Equals(groupInfo.GroupName, item.GroupName, StringComparison.Ordinal) ||
                            groupInfo.AlertType != item.AlertType ||
                            !groupInfo.WatchEnabled ||
                            groupInfo.WatchSource != item.Source ||
                            (!string.IsNullOrWhiteSpace(item.Notes) && !string.Equals(groupInfo.WatchNotes, item.Notes, StringComparison.Ordinal));

                        groupInfo.GroupName = item.GroupName;
                        groupInfo.AlertType = item.AlertType;
                        groupInfo.WatchEnabled = item.AlertType > AlertTypeEnum.None;
                        groupInfo.WatchSource = item.Source;
                        groupInfo.WatchLastSeenInFeedAt = nowUtc;
                        groupInfo.WatchRemovedAt = null;
                        groupInfo.WatchRemovedBy = null;
                        if (!string.IsNullOrWhiteSpace(item.Notes))
                        {
                            groupInfo.WatchNotes = item.Notes;
                        }
                        groupInfo.UpdatedAt = nowUtc;

                        if (hadChanges)
                        {
                            processedCount++;
                        }
                        logger.Debug($"Line {item.LineNumber}: Upserted Group ID '{item.GroupId}' with alert '{item.AlertType}'.");
                    }

                    serviceRegistry.GetDBContext().GroupInfos.Update(groupInfo);

                    gistProcessedCount++;
                    if (item.LineNumber % 50 == 0)
                    {
                        logger.Info($"GIST Group Processed {item.LineNumber} of {importList.Count()} records.");
                        await Task.Delay(10000); // Throttle processing to avoid overwhelming the API
                    }
                }
                catch (Exception ex)
                {
                    logger.Error(ex, $"Line {item.LineNumber}: Error processing Group ID '{item.GroupId}'");
                }
            }

            serviceRegistry.GetDBContext().SaveChanges();

            logger.Info($"GIST Group Updated/Added {processedCount} records");
            gistRecordCount = 0;
            gistProcessedCount = 0;

            return processedCount;
        }

        public async Task<GroupInfo?> AddUpdateGroupFromVRC(string? groupId)
        {
            if (serviceRegistry == null)
            {
                logger.Warn("ServiceRegistry is not initialized.");
                return null;
            }

            if (string.IsNullOrEmpty(groupId))
                return null;

            TailgrabDBContext dbContext = serviceRegistry.GetDBContext();
            GroupInfo? existing = dbContext.GroupInfos.Find(groupId);

            try
            {
                bool shouldUpdate = false;
                // Only update if the existing record is older than 12 hours
                if (existing != null)
                {
                    if (existing.UpdatedAt < DateTime.UtcNow.AddHours(-12))
                        shouldUpdate = true;
                }
                else
                {
                    shouldUpdate = true;
                }


                if (shouldUpdate)
                {
                    // Throttle processing to avoid overwhelming the API
                    await Task.Delay(1000);

                    Tailgrab.Clients.VRChat.VRChatClient vrcClient = serviceRegistry.GetVRChatAPIClient();
                    Result<Group?> groupResult = vrcClient.GetGroupById(groupId);
                    Group? group = groupResult.Value;

                    if (groupResult.HasException)
                    {
                        if (groupResult.Exception is ApiException apiException)
                        {
                            if (apiException.ErrorCode == 404)
                            {
                                logger.Warn($"Group '{groupId}' not found in VRChat API.");
                                if (existing != null)
                                {
                                    existing.AlertType = AlertTypeEnum.None;
                                    existing.WatchEnabled = false;
                                    existing.WatchRemovedAt = DateTime.UtcNow;
                                    existing.WatchRemovedBy = "VRC404";
                                    dbContext.GroupInfos.Update(existing);
                                    dbContext.SaveChanges();
                                    logger.Info($"Removed Group '{groupId}' from local database as it no longer exists in VRChat API.");
                                }
                                return null;
                            }
                            else
                            {
                                logger.Warn($"Failed to fetch Group '{groupId}': {apiException.Message}");
                                return null;
                            }
                        }
                    }

                    if (existing == null)
                    {

                        if (group == null)
                        {
                            logger.Warn($"Group '{groupId}' not found in VRChat API.");
                            return null;
                        }

                        GroupInfo newEntity = new()
                        {
                            GroupId = group.Id,
                            GroupName = group.Name ?? string.Empty,
                            AlertType = AlertTypeEnum.None,
                            WatchEnabled = false,
                            WatchSource = AvatarWatchSourceEnum.Unknown,
                            CreatedAt = group.CreatedAt,
                            UpdatedAt = DateTime.UtcNow
                        };

                        dbContext.GroupInfos.Add(newEntity);
                        dbContext.SaveChanges();
                        return newEntity;
                    }
                    else
                    {
                        if (group == null)
                        {
                            logger.Warn($"Group '{groupId}' not found in VRChat API.");
                            return null;
                        }

                        existing.GroupId = group.Id;
                        existing.GroupName = group.Name ?? string.Empty;
                        existing.CreatedAt = group.CreatedAt;
                        existing.UpdatedAt = DateTime.UtcNow;
                        dbContext.GroupInfos.Update(existing);
                        dbContext.SaveChanges();
                        return existing;
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn($"Failed to fetch Group '{groupId}': {ex.Message}");
            }

            return existing;
        }

        public async Task<string> GetGroupExport()
        {
            return await GetGroupExportInternal(includeV120Columns: true);
        }

        public async Task<string> GetGroupExportLegacy()
        {
            return await GetGroupExportInternal(includeV120Columns: false);
        }

        private async Task<string> GetGroupExportInternal(bool includeV120Columns)
        {
            try
            {
                if (serviceRegistry == null)
                {
                    return string.Empty;
                }

                var context = serviceRegistry.GetDBContext();
                if (context == null)
                {
                    logger.Warn("Database context is not available.");
                    return string.Empty;
                }

                var groupInfos = context.GroupInfos
                    .Where(g => g.WatchEnabled && g.AlertType > AlertTypeEnum.None)
                    .OrderBy(g => g.GroupName)
                    .ToList();

                if (groupInfos.Count == 0)
                {
                    logger.Info("No Groups with alerts found to export.");
                    return string.Empty;
                }

                var sb = new StringBuilder();
                foreach (var group in groupInfos)
                {
                    string alertTypeString = AlertTypeEnumMapper.MapEnumToString(group.AlertType);
                    if (includeV120Columns)
                    {
                        string watchSource = AvatarWatchSourceEnumMapper.MapEnumToString(group.WatchSource);
                        sb.AppendLine($"{Utility.EscapeCsvField(group.GroupId)},{Utility.EscapeCsvField(group.GroupName)},{Utility.EscapeCsvField(alertTypeString)},Upsert,{Utility.EscapeCsvField(watchSource)},{Utility.EscapeCsvField(group.WatchNotes ?? string.Empty)}");
                    }
                    else
                    {
                        sb.AppendLine($"{Utility.EscapeCsvField(group.GroupId)},{Utility.EscapeCsvField(group.GroupName)},{Utility.EscapeCsvField(alertTypeString)}");
                    }
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Failed to export group GIST data");
                return string.Empty;
            }
        }
        #endregion
    }


    #region Support DTO Classes
    public class GroupImportItem
    {
        public int LineNumber { get; set; }
        public string GroupId { get; set; }
        public string GroupName { get; set; }
        public AlertTypeEnum AlertType { get; set; }
        public GroupFeedOperation Operation { get; set; }
        public AvatarWatchSourceEnum Source { get; set; }
        public string Notes { get; set; }

        public GroupImportItem(int lineNumber, string groupId, string groupName, AlertTypeEnum alertType, GroupFeedOperation operation, AvatarWatchSourceEnum source, string notes)
        {
            LineNumber = lineNumber;
            GroupId = groupId;
            GroupName = groupName;
            AlertType = alertType;
            Operation = operation;
            Source = source;
            Notes = notes;
        }

        public override string ToString()
        {
            return $"Line {LineNumber}: GroupId={GroupId}, GroupName={GroupName}, AlertType={AlertType}, Operation={Operation}, Source={Source}";
        }
    }

    public enum GroupFeedOperation
    {
        Upsert = 0,
        Remove = 1
    }

    public class GroupInfoDTO(string groupId, AlertTypeEnum alertType, bool exists)
    {
        public string GroupId { get; set; } = groupId;
        public AlertTypeEnum AlertType { get; set; } = alertType;
        public bool Exists { get; set; } = exists;
    }

    public class UpdateGroupInfoResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public UpdateGroupInfoResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }
    }

    #endregion
}

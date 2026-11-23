using ConcurrentPriorityQueue.Core;
using NLog;
using OllamaSharp;
using OllamaSharp.Models;
using System.Diagnostics;
using System.Net.Http;
using Tailgrab.Common;
using Tailgrab.Events.Internal;
using Tailgrab.Models;
using Tailgrab.PlayerManagement;
using Tailgrab.PlayerManagement.SetupWizard;
using VRChat.API.Model;
using static Tailgrab.Clients.VRChat.VRChatClient;

namespace Tailgrab.Clients.Ollama
{
    /// <summary>
    /// Provides queue-based orchestration for profile and image AI evaluation through an Ollama API client, including
    /// configuration access, request dispatching, retry handling, caching checks, and player/event updates.
    /// </summary>
    /// <remarks>Reads and stores Ollama settings and secrets through the application configuration store.
    /// Processes queued profile and image evaluation work asynchronously, reuses existing evaluations from persistent
    /// storage when available, and publishes evaluation results to player state and domain events.</remarks>
    /// @TODO: Consider refactoring to separate concerns: configuration management, queue processing, Ollama API interaction, and player/event updates could be split into dedicated classes or services for better maintainability and testability.
    public class OllamaClient
    {
        public const int MaxRetries = 3;
        public static readonly Logger _Logger = LogManager.GetCurrentClassLogger();
        private ConcurrentPriorityQueue<IHavePriority<int>, int> _EvaluationQueue = new();
        private ServiceRegistry _ServiceRegistry;

        #region Ollama API Configuration

        public bool IsEnabled
        {
            get
            {
                return ConfigStore.GetStoredKeyBool(CommonConst.Registry_Ollama_API_Enabled, false);
            }
            set
            {
                ConfigStore.PutStoredKeyBool(CommonConst.Registry_Ollama_API_Enabled, value);
            }
        }

        public string Endpoint
        {
            get
            {
                return ConfigStore.GetStoredKeyString(CommonConst.Registry_Ollama_API_Endpoint) ?? CommonConst.Default_Ollama_API_Endpoint;
            }
            set
            {
                ConfigStore.PutStoredKeyString(CommonConst.Registry_Ollama_API_Endpoint, value);
            }
        }

        internal string ApiKey
        {
            get
            {
                return ConfigStore.LoadSecret(CommonConst.Registry_Ollama_API_Key) ?? string.Empty;
            }
            set
            {
                ConfigStore.SaveSecret(CommonConst.Registry_Ollama_API_Key, value);
            }
        }

        public string ProfilePrompt
        {
            get
            {
                return ConfigStore.GetStoredKeyString(CommonConst.Registry_Ollama_API_Prompt) ?? CommonConst.Default_Ollama_API_Prompt;
            }
            set
            {
                ConfigStore.PutStoredKeyString(CommonConst.Registry_Ollama_API_Prompt, value);
            }
        }

        public string ImagePrompt
        {
            get
            {
                return ConfigStore.GetStoredKeyString(CommonConst.Registry_Ollama_API_Image_Prompt) ?? CommonConst.Default_Ollama_API_Image_Prompt;
            }
            set
            {
                ConfigStore.PutStoredKeyString(CommonConst.Registry_Ollama_API_Image_Prompt, value);
            }
        }

        public string Model
        {
            get
            {
                return ConfigStore.GetStoredKeyString(CommonConst.Registry_Ollama_API_Model) ?? CommonConst.Default_Ollama_API_Model;
            }
            set
            {
                ConfigStore.PutStoredKeyString(CommonConst.Registry_Ollama_API_Model, value);
            }
        }
        #endregion


        public OllamaClient(ServiceRegistry registry)
        {
            _ServiceRegistry = registry ?? throw new ArgumentNullException(nameof(registry));
            _ = Task.Run(() => ProcessEvalutionQueueTasks(_EvaluationQueue, _ServiceRegistry, IsEnabled));
        }


        #region Queue Management
        public static async Task ProcessEvalutionQueueTasks(ConcurrentPriorityQueue<IHavePriority<int>, int> evalutationQueue, ServiceRegistry serviceRegistry, bool isEnabled)
        {
            if( SetupWizardHelper.IsFirstTimeSetup())
            {
                _Logger.Info($"AI Queue Paused due to incomplete Setup");
                return;
            }

            OllamaClient._Logger.Info($"AI Queue Running");

            OllamaApiClient? ollamaApi = (isEnabled) ? GetClient() : null;
            while (true)
            {
                // Process items from the priority queue
                while (true)
                {
                    var result = evalutationQueue.Dequeue();
                    if (result.IsSuccess)
                    {
                        if (result.Value is QueuedProcess item && item.UserId != null)
                        {
                            await ProfileEvaluateItem(isEnabled, evalutationQueue, serviceRegistry, ollamaApi, item);
                            continue;
                        }

                        if (result.Value is ImageReference imageReference)
                        {
                            await ImageReferenceEvaluateItem(isEnabled, evalutationQueue, serviceRegistry, ollamaApi, imageReference);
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

        public int GetQueueSize()
        {
            return _EvaluationQueue.Count;
        }

        public void EnqueuePriorityItem(IHavePriority<int> item)
        {
            _EvaluationQueue.Enqueue(item);
        }

        public void EnqueueImageEvaluationRequest(ImageReference item)
        {
            item.Prompt = ImagePrompt;
            item.Model = Model;

            _EvaluationQueue.Enqueue(item);
        }

        public void ClearQueue()
        {
            while (true)
            {
                if (_EvaluationQueue.Count == 0)
                {
                    break;  
                }
                _EvaluationQueue.Dequeue();
            }
        }

        private static OllamaApiClient? GetClient()
        {
            string? ollamaCloudKey = ConfigStore.LoadSecret(CommonConst.Registry_Ollama_API_Key);
            if (ollamaCloudKey == null)
            {
                _Logger.Warn("Ollama API credentials are not set");
                return null;
            }
            string ollamaEndpoint = ConfigStore.GetStoredKeyString(CommonConst.Registry_Ollama_API_Endpoint) ?? CommonConst.Default_Ollama_API_Endpoint;
            HttpClient client = new()
            {
                BaseAddress = new Uri(ollamaEndpoint)
            };
            client.DefaultRequestHeaders.Add("Authorization", "Bearer " + ollamaCloudKey);
            OllamaApiClient ollamaApi = new(client);

            return ollamaApi;
        }

        public static async Task<List<string>> GetModels() 
        {
            List<string> models = [];
            OllamaApiClient? ollamaApi = GetClient();
            if (ollamaApi is not null)
            {
                IEnumerable<Model> remoteModels = await ollamaApi.ListLocalModelsAsync();
                foreach (Model model in remoteModels) {
                    _Logger.Debug($"Model found: {model.Name}");
                    models.Add(model.Name);
                }

                models.Sort();
            }

            return models;

        }
        #endregion


        #region Profile Evaluation Selection
        public void CheckUserProfile(string userId)
        {
            _Logger.Debug($"Checking user user with AI : {userId}");

            try
            {
                QueuedProcess process = new()
                {
                    UserId = userId,
                    Priority = 10,
                    Prompt = ProfilePrompt,
                    Model = Model
                };

                string promptHash = Checksum.MD5Hash(ProfilePrompt);

                UpdateQueuedProcessWithPlayer(process);

                UserInfo? user = _ServiceRegistry.GetDBContext().UserInfos.Find(userId);
                if(user != null && user.LastProfileChecksum != promptHash)
                {
                    ProfileEvaluation? oldEvaluation = _ServiceRegistry.GetDBContext().ProfileEvaluations.Find(user.LastProfileChecksum);
                    if(oldEvaluation != null)
                    {
                        _ServiceRegistry.GetDBContext().ProfileEvaluations.Remove(oldEvaluation);
                        _ServiceRegistry.GetDBContext().SaveChanges();
                    }
                    _Logger.Debug($"Removed old User profile evaluatation for userId: {userId}");
                }

                ProfileEvaluation? evaluated = _ServiceRegistry.GetDBContext().ProfileEvaluations.Find(process.MD5Hash);
                if (evaluated != null && evaluated.PromptMd5Checksum == promptHash)
                {
                    UpdatePlayerWithEvaluation(process, evaluated);
                    process.Priority = 1; // Lower priority since we already have an evaluation
                }

                if (!IsUserProfileInQueue(process.UserId))
                {
                    _EvaluationQueue.Enqueue(process);
                }
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error fetching user user for userId: {userId}");

            }
        }

        private bool IsUserProfileInQueue(string userId)
        {
            foreach (var item in _EvaluationQueue)
            {
                if (item is QueuedProcess queuedProcess && queuedProcess.UserId == userId)
                {
                    return true;
                }
            }
            return false;
        }

        private async void UpdateQueuedProcessWithPlayer(QueuedProcess item)
        {
            VRChatUserProfileEntry? vrcProfile = await _ServiceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(item.UserId);
            string? accountThumbnailUrl = !string.IsNullOrEmpty(vrcProfile?.ProfileIconUrl) ? vrcProfile.ProfileIconUrl : vrcProfile?.ProfileBannerUrl;
            if (vrcProfile != null)
            {
                item.IsFriend = vrcProfile.IsFriend;
                item.UserBio = vrcProfile.ProfileTextFormated;
                item.ProfileUrl = accountThumbnailUrl;
                item.UserTrustClass = TrustClassEnumMapper.MapTagsToEnum(vrcProfile.Tags);
                if (vrcProfile.AgeVerified)
                    item.AgeVerification = AgeVerificationEnumMapper.MapAgeVerificationStatusToEnum(vrcProfile.AgeVerificationStatus);
            }
        }

        private static async Task<bool> ProfileEvaluateItem(bool isEnabled, ConcurrentPriorityQueue<IHavePriority<int>, int> priorityQueue, ServiceRegistry serviceRegistry, OllamaApiClient? ollamaApi, QueuedProcess item)
        {
            try
            {
                string promptHash = Checksum.MD5Hash(item.Prompt);

                TailgrabDBContext dBContext = serviceRegistry.GetDBContext();
                VRChatUserProfileEntry? vrcProfile = await serviceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(item.UserId);
                if (vrcProfile == null)
                {
                    _Logger.Warn($"User profile not found for userId: {item.UserId}. Skipping evaluation.");
                    return false;
                }

                serviceRegistry.GetPlayerManager().UpdatePlayerUserFromVRCProfile(vrcProfile, item.MD5Hash);

                if (ollamaApi != null)
                {
                    _Logger.Debug($"Processing AI Evaluation Queued item for userId: {item.UserId}");
                    // Process the dequeued item
                    if (!string.IsNullOrEmpty(item.MD5Hash))
                    {
                        // Only when the Item has a valid hash 
                        // Check if already profileText
                        ProfileEvaluation? evaluated = serviceRegistry.GetDBContext().ProfileEvaluations.Find(item.MD5Hash);
                        if (evaluated == null || evaluated.PromptMd5Checksum != promptHash)
                        {
                            if (item.retries >= MaxRetries)
                            {
                                _Logger.Warn($"Max retries reached for userId: {item.UserId}. Skipping evaluation.");
                                return false;
                            }

                            ProfileEvaluation? evaluation = new ProfileEvaluation();
                            if ( isEnabled )
                            {
                                evaluation = await PerformOllamaGeneration(ollamaApi, item);
                                // if we got a response save it to the database
                                if (evaluation != null)
                                {
                                    ProfileEvaluation? evaluationDb = dBContext.ProfileEvaluations.FirstOrDefault(evaluation => evaluation.Md5checksum == item.MD5Hash);
                                    if (evaluationDb != null)
                                    {
                                        evaluationDb.Evaluation = evaluation.Evaluation;
                                        evaluationDb.LastDateTime = DateTime.UtcNow;
                                        evaluationDb.PromptMd5Checksum = promptHash;
                                        dBContext.Update(evaluationDb);
                                    }
                                    else
                                    {
                                        evaluation.Md5checksum = item.MD5Hash ?? string.Empty;
                                        evaluation.PromptMd5Checksum = promptHash;
                                        dBContext.Add(evaluation);
                                    }
                                    dBContext.SaveChanges();

                                    UpdatePlayerWithEvaluation(item, evaluation);
                                }
                                else
                                {
                                    // Retry the item by re-enqueuing it with incremented retries
                                    item.retries++;
                                    _Logger.Warn($"Ollama evaluation failed for userId: {item.UserId}. Retrying ({item.retries}/{MaxRetries})...");
                                    if (!priorityQueue.Any(items => ((QueuedProcess)items).UserId == item.UserId))
                                    {
                                        priorityQueue.Enqueue(item);
                                    }
                                }
                            }
                        }
                        else
                        {
                            UpdatePlayerWithEvaluation(item, evaluated);
                        }
                    }
                }

                PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, vrcProfile.DisplayName);
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error fetching user user for userId: {item.UserId}");
            }

            return true;
        }

        public static async Task<ProfileEvaluation?> PerformOllamaGeneration(OllamaApiClient ollamaApi, QueuedProcess item)
        {
            try
            {
                GenerateRequest request = new()
                {
                    Model = item.Model,
                    Prompt = string.Concat(item.Prompt, item.UserBio ?? string.Empty),
                    Stream = false
                };

                ProfileEvaluation? evaluation = new()
                {
                    Md5checksum = item.MD5Hash ?? string.Empty,
                    PromptMd5Checksum = Checksum.MD5Hash(item.Prompt),
                    ProfileText = System.Text.Encoding.UTF8.GetBytes(item.UserBio ?? string.Empty),
                    LastDateTime = DateTime.UtcNow
                };

                // Create and start the stopwatch
                Stopwatch stopwatch = new();
                stopwatch.Start();

                await ollamaApi.GenerateAsync(request).StreamToEndAsync(responseTask =>
                {
                    string response = responseTask?.Response ?? string.Empty;
                    string logProblems = responseTask?.Logprobs != null ? string.Join(", ", responseTask.Logprobs) : "No logprobs";
                    evaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes(response);
                });

                // Stop and retrieve elapsed time
                stopwatch.Stop();
                TimeSpan ts = stopwatch.Elapsed;

                _Logger.Info($"Ollama API Call Time elapsed: {ts.TotalMilliseconds} ms");

                return evaluation;
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error processing Ollama request for userId: {item.UserId} - {ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// Test method for user prompt evaluation
        /// </summary>
        /// <param name="userId">VRChat User ID to test</param>
        /// <param name="prompt">AI prompt to use for evaluation</param>
        /// <param name="model">Ollama model name to use</param>
        /// <returns>AI evaluation result</returns>
        public static async Task<ProfileEvaluation?> TestProfilePrompt(ServiceRegistry serviceRegistry, string userId, string prompt, string model)
        {
            ProfileEvaluation profileEvaluation = new();

            try
            {
                var ollamaClient = GetClient();
                if (ollamaClient == null)
                {
                    profileEvaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes("Error: Could not create Ollama ollamaClient. Please check credentials.");
                    return profileEvaluation;
                }

                var vrcClient = serviceRegistry.GetVRChatAPIClient();
                if (vrcClient == null)
                {
                    profileEvaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes("Error: Could not create VRChat API client. Please check credentials.");
                    return profileEvaluation;
                }

                VRChatUserProfileEntry? vrcProfile = await serviceRegistry.GetVRChatAPIClient().GetCachedUserProfileAsync(userId);
                if (vrcProfile == null)
                {
                    profileEvaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes($"Error: Could not create get User profile not found for userId: {userId}. Skipping evaluation.");
                    return profileEvaluation;
                }

                QueuedProcess item = new()
                {
                    UserId = userId,
                    Priority = 1,
                    Prompt = prompt,
                    Model = model
                };

                item.IsFriend = vrcProfile.IsFriend;
                item.UserBio = vrcProfile.ProfileTextFormated;

                _Logger.Debug($"Processing AI Evaluation Queued item for userId: {userId}");
                // Process the dequeued item
                if (!string.IsNullOrEmpty(item.MD5Hash))
                {
                    ProfileEvaluation? evaluation = await PerformOllamaGeneration(ollamaClient, item);
                    return evaluation;
                }

            }
            catch (Exception ex)
            {
                _Logger.Error(ex, "Failed to test user prompt");
                profileEvaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes($"Error testing user prompt: {ex.Message}");
            }

            profileEvaluation.Evaluation = System.Text.Encoding.UTF8.GetBytes("Error: User user is empty or invalid.");
            return profileEvaluation;
        }

        private static void UpdatePlayerWithEvaluation(QueuedProcess item, ProfileEvaluation evaluation)
        {
            Player? player = PlayerManager.GetPlayerByUserId(item.UserId ?? string.Empty);
            if (player != null)
            {
                player.UserBio = item.UserBio;
                player.AIEval = System.Text.Encoding.UTF8.GetString(evaluation.Evaluation);
                player.IsFriend = item.IsFriend;
                player.ProfileImage = item.ProfileUrl ?? player.ProfileImage;
                player.UserTrustClass = item.UserTrustClass;
                player.AgeVerified = item.AgeVerification;

                ProfileViewUpdate(player);
            }
        }

        private static void ProfileViewUpdate(Player player)
        {
            AIEvalutionEnum evaluationEnum = AIEvalutionEnumMapper.MapEvaluationToEnum(player.AIEval);

            if (evaluationEnum > AIEvalutionEnum.OK)
            {
                switch (evaluationEnum)
                {
                    case AIEvalutionEnum.HARASSMENT_AND_BULLYING:
                        player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Nuisance, "Hate");
                        SoundManager.PlayAlertSound(CommonConst.Profile_Alert_Key, AlertTypeEnum.Nuisance);
                        break;
                    case AIEvalutionEnum.EXPLICIT_SEXUAL:
                        player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Nuisance, "Sexual");
                        SoundManager.PlayAlertSound(CommonConst.Profile_Alert_Key, AlertTypeEnum.Nuisance);
                        break;
                    case AIEvalutionEnum.SELF_HARM:
                        player.AddAlertMessage(AlertClassEnum.Profile, AlertTypeEnum.Watch, "Self-Harm");
                        SoundManager.PlayAlertSound(CommonConst.Profile_Alert_Key, AlertTypeEnum.Watch);
                        break;
                }

                PlayerManager.AddPlayerEventByUserId(player.UserId ?? string.Empty,
                PlayerEvent.EventType.ProfileWatch, $"User user was flagged by the AI : {AIEvalutionEnumMapper.MapEnumToDescription(evaluationEnum)}");
            }

            PlayerManager.OnPlayerChanged(PlayerChangedEventArgs.ChangeType.Updated, player);
        }
        #endregion


        #region Image Evaluation Selection
        internal async Task<ImageEvaluation?> ClassifyImageList(string userId, string assetId, List<string> imageUrlList)
        {
            _Logger.Debug($"Classifying image from Asset: {assetId} URI: {imageUrlList.ToArray()}");

            try
            {
                if (ApiKey == null)
                {
                    _Logger.Warn("Ollama API credentials are not set");
                    return null;
                }

                ImageReference? imageReference = await _ServiceRegistry.GetVRChatAPIClient().GetImageReference(assetId, userId, imageUrlList);
                if (imageReference != null)
                {
                    ImageEvaluation? imageEvaluation = CheckImageReferenceReview(imageReference, _ServiceRegistry);
                    if (imageEvaluation == null)
                    {
                        using HttpClient ollamaHttpClient = new();
                        // Create Ollama ollamaClient
                        ollamaHttpClient.BaseAddress = new Uri(Endpoint);
                        ollamaHttpClient.DefaultRequestHeaders.Add("Authorization", "Bearer " + ApiKey);

                        using OllamaApiClient ollamaApi = new(ollamaHttpClient);
                        GenerateRequest request = new()
                        {
                            Model = Model,
                            Prompt = ImagePrompt,
                            Images = [.. imageReference.Base64Data],
                            Stream = false
                        };

                        GenerateDoneResponseStream? response = await ollamaApi.GenerateAsync(request).StreamToEndAsync();

                        _Logger.Debug($"Image classified for InventoryId: {imageReference.InventoryId} as {response?.Response}");
                        imageEvaluation = SaveImageEvaluation(imageReference, response?.Response, _ServiceRegistry);

                        return imageEvaluation;
                    }
                    else
                    {
                        _Logger.Debug($"Image already classified for AssetId : {imageReference.InventoryId}");
                        return imageEvaluation;
                    }
                }
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error classifying image from URI: {imageUrlList.ToArray()}");
            }

            return null;
        }

        public static async Task<string> TestImagePrompt(string model, string prompt, string imagePath)
        {
            string imageEvaluation = string.Empty;
            _Logger.Debug($"Testing image URI: {imagePath}, {model}, {prompt}");

            try
            {
                var ollamaClient = GetClient();
                if (ollamaClient == null)
                {
                    imageEvaluation = "Error: Could not create Ollama ollamaClient. Please check credentials.";
                    return imageEvaluation;
                }

                imageEvaluation = await PerformOllamaImageGeneration(ollamaClient, model, prompt, imagePath);
                return imageEvaluation;
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error classifying image from : {imagePath}");
            }

            return imageEvaluation;
        }

        private static async Task ImageReferenceEvaluateItem(
            bool isEnabled,
            ConcurrentPriorityQueue<IHavePriority<int>, int> evalutationQueue, 
            ServiceRegistry serviceRegistry,
            OllamaApiClient? ollamaApi, 
            ImageReference imageReference)
        {
            _Logger.Debug($"Classifying image from Asset: {imageReference.InventoryId} URI: {imageReference.ItemContentUrl}");
            ImageEvaluation? imageEvaluation = new ImageEvaluation();
            try
            {
                // If No AI Evaluation, then return a standard "No AI Evaluation" payload
                if(!isEnabled)
                {
                    NoImageEvaluationPayload(serviceRegistry, imageReference, imageEvaluation);
                    return;
                }

                if (ollamaApi == null)
                {
                    NoImageEvaluationPayload(serviceRegistry, imageReference, imageEvaluation);
                    return;
                }

                imageEvaluation = CheckImageReferenceReview(imageReference, serviceRegistry);
                if (imageEvaluation == null)
                {
                    _Logger.Debug( $"Processing AI Image Evaluation Queued item for AssetId: {imageReference.ToString()}");

                    GenerateRequest request = new()
                    {
                        Model = imageReference.Model,
                        Prompt = imageReference.Prompt,
                        Images = [.. imageReference.Base64Data],
                        Stream = false
                    };

                    GenerateDoneResponseStream? response = await ollamaApi.GenerateAsync(request).StreamToEndAsync();

                    _Logger.Debug($"Image classified for Print InventoryId: {imageReference.InventoryId} as {response?.Response}");
                    imageEvaluation = SaveImageEvaluation(imageReference, response?.Response, serviceRegistry);
                }
                else
                {
                    _Logger.Debug($"Image already classified for AssetId : {imageReference.InventoryId}");
                }

                UpdatePlayerView(serviceRegistry, imageReference, imageEvaluation);

                return;
            }
            catch (Exception ex)
            {
                _Logger.Warn($"Ollama image classification failed for AssetId: {imageReference.InventoryId} / {imageReference.ItemContentUrl}. Retrying ({imageReference.retries}/{MaxRetries}) due to {ex.Message}");
                imageReference.retries++;
                if (imageReference.retries < MaxRetries)
                {
                    if (!evalutationQueue.Any(items => ((ImageReference)items).InventoryId == imageReference.InventoryId))
                    {
                        evalutationQueue.Enqueue(imageReference);
                    }
                }
                else
                {
                    _Logger.Warn($"Max retries reached for AssetId: {imageReference.InventoryId}. Skipping classification.");
                    UpdatePlayerView(serviceRegistry, imageReference, imageEvaluation);
                }
            }

            return;
        }

        private static void NoImageEvaluationPayload(ServiceRegistry serviceRegistry, ImageReference imageReference, ImageEvaluation? imageEvaluation)
        {
            ImageEvaluation evaluation = new()
            {
                InventoryId = imageReference.InventoryId,
                UserId = imageReference.UserId,
                Md5checksum = imageReference.Md5Hash,
                Evaluation = System.Text.Encoding.UTF8.GetBytes("No AI Evaluation."),
                LastDateTime = DateTime.UtcNow,
                IsIgnored = false
            };
            UpdatePlayerView(serviceRegistry, imageReference, imageEvaluation);
        }

        public static async Task<string> PerformOllamaImageGeneration(OllamaApiClient ollamaApi, string model, string prompt, string imagePath)
        {
            string evaluation = string.Empty;
            try
            {
                // Create and start the stopwatch
                Stopwatch stopwatch = new();
                stopwatch.Start();

                byte[] contentBytes = System.IO.File.ReadAllBytes(imagePath);
                string contentB64 = Convert.ToBase64String(contentBytes);

                GenerateRequest request = new()
                {
                    Model = model,
                    Prompt = prompt,
                    Images = [contentB64],
                    Stream = false
                };

                await ollamaApi.GenerateAsync(request).StreamToEndAsync(responseTask =>
                {
                    string response = responseTask?.Response ?? string.Empty;
                    evaluation = response;
                });

                // Stop and retrieve elapsed time
                stopwatch.Stop();
                TimeSpan ts = stopwatch.Elapsed;

                _Logger.Info($"Ollama Image API Call Time elapsed: {ts.TotalMilliseconds} ms");

                return evaluation;
            }
            catch (Exception ex)
            {
                _Logger.Error(ex, $"Error processing Ollama request for ImageName : {imagePath} - {ex.Message}");
            }

            return evaluation;
        }

        private static ImageEvaluation? CheckImageReferenceReview(ImageReference imageReference, ServiceRegistry serviceRegistry)
        {
            TailgrabDBContext dBContext = serviceRegistry.GetDBContext();
            ImageEvaluation? evaluated = dBContext.ImageEvaluations.Find(imageReference.InventoryId);
            if (evaluated != null)
            {
                _Logger.Debug($"Image already reviewed for InventoryId: {imageReference.InventoryId}");
                return evaluated;
            }

            return null;
        }

        private static ImageEvaluation? SaveImageEvaluation(ImageReference imageReference, string? response, ServiceRegistry serviceRegistry)
        {
            if (response != null)
            {
                ImageEvaluation evaluation = new()
                {
                    InventoryId = imageReference.InventoryId,
                    UserId = imageReference.UserId,
                    Md5checksum = imageReference.Md5Hash,
                    Evaluation = System.Text.Encoding.UTF8.GetBytes(response ?? string.Empty),
                    LastDateTime = DateTime.UtcNow,
                    IsIgnored = false
                };
                TailgrabDBContext dBContext = serviceRegistry.GetDBContext();
                dBContext.Add(evaluation);
                dBContext.SaveChanges();
                return evaluation;
            }

            return null;
        }

        private static void UpdatePlayerView(ServiceRegistry serviceRegistry, ImageReference imageReference, ImageEvaluation? imageEvaluation)
        {
            if (imageReference.ItemType.Equals("Print",StringComparison.OrdinalIgnoreCase) && imageReference.PrintInfo != null)
            {
                serviceRegistry.Notify(new PrintAIEvaluationEvent(
                    imageReference.PrintInfo.Id,
                    imageEvaluation ?? new ImageEvaluation(),
                    DateTime.Now
                ));
                //serviceRegistry.GetPrintManager().UpdatePlayerPrint(imageReference.PrintInfo, imageEvaluation);
            }

            if( imageReference.ItemType.Equals("Emoji",StringComparison.OrdinalIgnoreCase))
            {
                serviceRegistry.Notify(new EmojiAIEvaluationEvent(
                    imageReference,
                    imageEvaluation ?? new ImageEvaluation(),
                    DateTime.Now
                ));
            }

            if (imageReference.ItemType.Equals("Sticker",StringComparison.OrdinalIgnoreCase))
            {
                serviceRegistry.Notify(new StickerAIEvaluationEvent(
                    imageReference,
                    imageEvaluation ?? new ImageEvaluation(),
                    DateTime.Now
                ));
            }
        }

        #endregion
    }
}

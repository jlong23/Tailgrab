using Microsoft.VisualBasic.ApplicationServices;
using NLog;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using Tailgrab.Clients.Ollama;
using Tailgrab.Common;
using Tailgrab.Events.Internal;
using Tailgrab.Events.VRChat;
using Tailgrab.Models;
using Tailgrab.PlayerManagement;
using VRChat.API.Model;

namespace Tailgrab.Manager
{
    public class PrintManager : IObserver<IInternalEvent>, IObserver<IVRChatEvent>
    {
        protected static readonly Logger _Logger = LogManager.GetCurrentClassLogger();
        private static ServiceRegistry? serviceRegistry;

        private Dictionary<string, PrintReference> _PrintReferences = new();

        private WorldInstanceInfo? _CurrentInstance;

        [SetsRequiredMembers]
        public PrintManager(ServiceRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry), "ServiceRegistry parameter cannot be null.");
            }
            serviceRegistry = registry;
        }

        public void SetCurrentInstance(WorldInstanceInfo currentInstance)
        {
            if(currentInstance == null)
            {                
                throw new ArgumentNullException(nameof(currentInstance), "Current instance cannot be null.");
            }

            if( _CurrentInstance != null && _CurrentInstance.InstanceId == currentInstance.InstanceId)
            {
                _Logger.Debug($"Current instance is already set to {currentInstance.InstanceId}. No update needed.");
                return;
            }

            _PrintReferences.Clear();
            _CurrentInstance = currentInstance;
            _Logger.Info($"World instance changed to {currentInstance.ToInstanceId()}. Cleared all print references.");
        }

        public async Task<Print?> AddPrintSpawn(string printId, DateTime? eventTime)
        {
            if (printId == null) { return null; }
            if (serviceRegistry == null) { return null; }

            Print? printInfo = serviceRegistry.GetVRChatAPIClient().GetPrintInfo(printId);
            if (printInfo != null)
            {
                var ollamaClient = serviceRegistry.GetOllamaAPIClient();
                if (ollamaClient != null)
                {
                    List<string> base64Images = await serviceRegistry.GetVRChatAPIClient().DownloadContentUrls(new List<string> { printInfo.Files.Image }) ?? new List<string>();

                    ImageReference processItem = new ImageReference
                    {
                        Priority = CommonConst.IMAGE_EVALUATION_PRIORITY_PRINT,
                        InventoryId = printId,
                        UserId = printInfo.OwnerId,
                        Base64Data = base64Images,
                        ItemName = FormatPrintInfo(printInfo),
                        ItemContentUrl = printInfo.Files.Image,
                        ItemType = "Print",
                        PrintInfo = printInfo
                    };

                    ollamaClient.EnqueueImageEvaluationRequest(processItem);
                }

                PrintReference reference = new PrintReference
                {
                    PrintId = printId,
                    PrintInfo = printInfo,
                    InstanceInfo = _CurrentInstance,
                    SpawnedAt = eventTime ?? DateTime.Now
                };

                _PrintReferences[printId] = reference;
                _Logger.Info($"Fetched print item: {printId} / ({printInfo.Note}) for userId {printInfo.OwnerId} / URL : {printInfo.Files.Image}");
                _Logger.Debug($"PrintReference : {_PrintReferences.Count()}");

                return printInfo;
            }

            return null;
        }

        public async Task<Print?> AddPrint(string printId, DateTime? eventTime)
        {
            if (printId == null) { return null; }
            if (serviceRegistry == null) { return null; }

            Print? printInfo = serviceRegistry.GetVRChatAPIClient().GetPrintInfo(printId);
            if (printInfo != null)
            {
                PrintReference reference = new PrintReference
                {
                    PrintId = printId,
                    PrintInfo = printInfo,
                    InstanceInfo = _CurrentInstance,
                    SpawnedAt = eventTime ?? DateTime.Now
                };

                serviceRegistry.Notify(new PrintSpawnedEvent(printId, eventTime ?? DateTime.Now));

                return printInfo;
            }

            return null;
        }

        public void UpdatePlayerPrint(Print? printInfo, ImageEvaluation? evaluated)
        {
            if (serviceRegistry == null) { return; }
            
            if (printInfo == null) { return; }

            string evaluatedText = string.Empty;
            string aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.NOT_AVAILABLE);
            Player? player = PlayerManager.GetPlayerByUserId(printInfo.OwnerId);

            if (player != null)
            {
                if (evaluated != null)
                {
                    evaluatedText = System.Text.Encoding.UTF8.GetString(evaluated.Evaluation ?? Array.Empty<byte>());
                    if (string.IsNullOrEmpty(evaluatedText))
                    {
                        evaluatedText = CommonConst.TEXT_NO_AI_EVALUATION;
                    }
                    aiClassification = AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnumMapper.MapEvaluationToEnum(evaluatedText)) ?? AIEvalutionEnumMapper.MapEnumToDescription(AIEvalutionEnum.INVALID_RESPONSE);

                    PrintReference? reference = _PrintReferences.GetValueOrDefault(printInfo.Id);
                    if( reference != null)
                    {
                        _PrintReferences[printInfo.Id].Evaluation = evaluated;
                    }                        

                    _Logger.Info($"Ollama classification for Print item {printInfo.Id}: {aiClassification}: {evaluatedText}");
                    AIEvalutionEnum classification = AIEvalutionEnumMapper.MapEvaluationToEnum(evaluatedText);
                    if (classification > AIEvalutionEnum.OK && !evaluated.IsIgnored)
                    {
                        player = PlayerManager.AddPlayerEventByUserId(printInfo.OwnerId, PlayerEvent.EventType.Print, $"AI Evaluation: Print {printInfo.Id} was classified {aiClassification}");
                        PlayerManager.AddPlayerEventByUserId(printInfo.OwnerId, PlayerEvent.EventType.Print, $"AI Evaluation Description: {evaluatedText}");
                        player?.AddAlertMessage(AlertClassEnum.Print, AlertTypeEnum.Nuisance, $"{aiClassification}");
                    }
                }

                player?.PrintData[printInfo.Id] = new PlayerPrint(printInfo.Id, printInfo.OwnerId, printInfo.CreatedAt,
                    printInfo.Files.Image, printInfo.AuthorName, evaluatedText, aiClassification);
            }
        }

        public List<PrintReference> GetAllPrintReferences()
        {
            return _PrintReferences.Values.ToList();
        }

        public PrintReference? GetPrintReference(string printId)
        {
            if (string.IsNullOrEmpty(printId))
            {
                _Logger.Warn("GetPrintReference called with null or empty printId.");
                return null;
            }
            if (_PrintReferences.TryGetValue(printId, out PrintReference? reference))
            {
                return reference;
            }
            else
            {
                _Logger.Warn($"No print reference found for Print ID: {printId}.");
                return null;
            }
        }

        private void UpdatePlayerPrintEvaluation(string printId, ImageEvaluation? evaluated)
        {
            if( evaluated == null) { return; }
            PrintReference? reference = GetPrintReference(printId);
            if (reference == null || reference.PrintInfo == null)
            {
                _Logger.Warn($"No print reference found for Print ID: {printId}. Cannot update player print evaluation.");
                return;
            }

            UpdatePlayerPrint(reference.PrintInfo, evaluated);
        }

        private static string FormatPrintInfo(Print printInfo)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Print ID: {printInfo.Id}");
            sb.AppendLine($"Owner ID: {printInfo.OwnerId}");
            sb.AppendLine($"Author Name: {printInfo.AuthorName}");
            sb.AppendLine($"World ID: {printInfo.WorldId}");
            sb.AppendLine($"World Name: {printInfo.WorldName}");
            sb.AppendLine($"Created At: {printInfo.CreatedAt}");
            sb.AppendLine($"Files: {string.Join(", ", printInfo.Files)}");
            return sb.ToString();
        }


        #region IObserver<IVRChatEvent> Implementation
        public void OnNext(IVRChatEvent vrChatEvent)
        {
            switch (vrChatEvent.VRChatEventType)
            {
                case VRChatEventType.PrintSpawned:
                    PrintSpawnedEvent printSpawnedEvent = (PrintSpawnedEvent) vrChatEvent;
                    Task.Run(() => AddPrintSpawn(printSpawnedEvent.PrintId, printSpawnedEvent.SpawnedAt));
                    break;
                case VRChatEventType.WorldChanged:
                    WorldChangedEvent worldChangedEvent = (WorldChangedEvent)vrChatEvent;
                    SetCurrentInstance(worldChangedEvent.WorldInstanceInfo);
                    break;
                // Handle other VRChat event types here if needed
                default:
                    _Logger.Debug($"Received unhandled VRChat event type: {vrChatEvent.VRChatEventType}");
                    break;
            }
        }

        public void OnNext(IInternalEvent internalEvent)
        {
            switch (internalEvent.InternalType)
            {
                case InternalEventType.PrintAIEvaluation:
                    PrintAIEvaluationEvent evaluationCompletedEvent = (PrintAIEvaluationEvent)internalEvent;
                    UpdatePlayerPrintEvaluation(evaluationCompletedEvent.PrintId, evaluationCompletedEvent.EvaluationResult);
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

    public class PrintReference
    {
        public string PrintId { get; set; } = string.Empty;
        public Print? PrintInfo { get; set; }
        public WorldInstanceInfo? InstanceInfo { get; set; }
        public ImageEvaluation? Evaluation { get; set; }
        public DateTime SpawnedAt { get; set; } = DateTime.Now;
    }
}

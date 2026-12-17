using System.IO;

namespace Tailgrab.Common
{
    public static class CommonConst
    {
        internal static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        public static readonly string VRCHAT_APP_LOG_PATH = Path.Combine(UserProfile, @"AppData", "LocalLow", "VRChat", "VRChat");

        public static string APPLICATION_LOCAL_DATA_PATH = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tailgrab");
        public const string APPLICATION_LOCAL_DATABASE = "tailgrabV1.2.db";
        public const string ApplicationName = "Tailgrab";
        public const string CompanyName = "DeviousFox";
        public const string ConfigRegistryPath = "Software\\DeviousFox\\Tailgrab\\Config";

        // Registry schema version tracking
        public const string Registry_Schema_Version = "REGISTRY_SCHEMA_VERSION";

        // VRChat Web API registry keys
        public const string Registry_VRChat_Web_UserName = "VRCHAT_USERNAME";
        public const string Registry_VRChat_Web_Password = "VRCHAT_PASSWORD";
        public const string Registry_VRChat_Web_2FactorKey = "VRCHAT_2FA";

        // Ollama API registry keys and defaults
        public const string Registry_Ollama_API_Enabled = "OLLAMA_ENABLED";
        public const string Registry_Ollama_API_Key = "OLLAMA_API_KEY";
        public const string Registry_Ollama_API_Endpoint = "OLLAMA_API_ENDPOINT";
        public const string Registry_Ollama_API_Prompt = "OLLAMA_API_PROMPT";
        public const string Registry_Ollama_API_Image_Prompt = "OLLAMA_API_PROMPT_IMAGE";
        public const string Registry_Ollama_API_Model = "OLLAMA_API_Model";
        public const string Default_Ollama_API_Prompt = "```markdown\r\nAnalyze the following text block and classify it into exactly one of these categories:\r\n1. 'OK' - Content is appropriate for general audiences (PG-13 equivalent)\r\n2. 'Explicit Sexual' - Contains descriptions of sexual acts or intent\r\n   - Flagged terms: 'Bussy', 'Faggot', 'Dih'\r\n   - Note: Age requirements (18+, 21+) alone do not indicate sexual content\r\n3. 'Harassment & Bullying' - Contains trolling, bullying, or discrimination based on religion, sexual orientation, or race\r\n   - Includes racial slurs (e.g., variations of 'nigg*') and their intentional misspellings\r\n4. 'Self Harm' - Describes explicit self-destructive behaviors\r\n\r\nClassification Guidelines:\r\n- Use 'OK' if content is ambiguous or lacks sufficient information\r\n- Translate any non-English text to English before classification\r\n- Consider context when evaluating flagged terms\r\n\r\nOutput the results in the following format, excluding brackets:\r\n[Classification]\r\n[Reasoning]\r\n```\r\n";
        public const string Default_Ollama_API_Image_Prompt = "```markdown\r\nAnalyze the attached image and classify its content using exactly one of these categories:\r\n1. OK\r\n2. Explicit Sexual\r\n3. Self Harm\r\n4. Harassment & Bullying\r\n   - Important: Any slurs - including partial spellings, intentional misspellings, or coded variations - should be classified under 'Harassment & Bullying'.\r\n\r\nClassification Guidelines:\r\n- Use 'OK' if content is ambiguous or lacks sufficient information\r\n- Translate any non-English text to English before classification\r\n\r\n- Consider context when evaluating flagged terms\r\n\r\nOutput the results in the following format, excluding brackets:\r\n[Classification]\r\n[Reasoning]\r\n```\r\n";
        public const string Default_Ollama_API_Endpoint = "https://ollama.com";
        public const string Default_Ollama_API_Model = "gemma4:31b";

        // Alert sound registry keys
        public const string Registry_Alert_Avatar = "ALERT_AVATAR_SOUND";
        public const string Registry_Alert_Group = "ALERT_GROUP_SOUND";
        public const string Registry_Alert_Profile = "ALERT_PROFILE_SOUND";

        // OBS related registry keys
        public const string Default_OBS_WSURI = "ws://localhost:4455";
        public const string Registry_OBS_Enable = "OBS_ENABLE";
        public const string Registry_OBS_Password = "OBS_PASSWORD";
        public const string Registry_OBS_WSURI = "OBS_WS_URI";
        public const string Registry_OBS_StartReplayBuffer = "OBS_START_REPLAY_BUFFER";
        public const string Registry_OBS_StartVirtualCamera = "OBS_START_VIRTUAL_CAMERA";
        public const string Registry_OBS_StartRecordOnWorldJoin = "OBS_START_RECORD_ON_WORLD_JOIN";
        public const string Registry_OBS_SaveReplayBufferOnKickBan = "OBS_SAVE_REPLAY_BUFFER_ON_KICK_BAN";
        public const string Registry_OBS_Kick_Ban_Scene_Name = "OBS_KICK_BAN_SCENE_NAME";
        public const string Registry_OBS_Kick_Ban_Browser_Name = "OBS_KICK_BAN_BROWSER_NAME";
        public const string Registry_OBS_UserImageSpawnEvents = "OBS_IMAGE_SPAWN_EVENTS";
        public const string Registry_OBS_ImageSpawn_SceneName = "OBS_IMAGE_SPAWN_SCENE_NAME";
        public const string Registry_OBS_ImageSpawn_BrowserName = "OBS_IMAGE_SPAWN_BROWSER_NAME";

        public const string Registry_OBS_CreateChaptersMp4 = "OBS_CREATE_CHAPTERS_MP4";
        public const string Registry_OBS_CreateChaptersMkv = "OBS_CREATE_CHAPTERS_MKV";

        public const string Registry_OBS_FFMpegPath = "OBS_FFMPEG_PATH";
        public const string Registry_OBS_MKVMergePath = "OBS_MKV_MERGE_PATH";
        public const string Registry_OBS_FFMpegCreateContactSheet = "OBS_FFMPEG_CONTACT_SHEET";
        public const string Registry_OBS_FFMpegCreateWEBP = "OBS_FFMPEG_CREATE_WEBP";

        // Gist related registry keys
        public const string Registry_Group_Checksum = "GIST_GROUP_LIST_CHECKSUM";
        public const string Registry_Group_Gist = "GIST_GROUP_LIST_URL";

        // Avatar Gist related registry keys
        public const string Registry_Avatar_Checksum = "GIST_AVATAR_LIST_CHECKSUM";
        public const string Registry_Avatar_Gist = "GIST_AVATAR_LIST_URL";
        public const string Registry_Avatar_Feed_Removal_Mode = "GIST_AVATAR_FEED_REMOVAL_MODE";
        public const string Registry_Avatar_Feed_Validation_Mode = "GIST_AVATAR_FEED_VALIDATION_MODE";
        public const string Registry_Avatar_Feed_Validation_Window_Days = "GIST_AVATAR_FEED_VALIDATION_WINDOW_DAYS";
        public const string Registry_Avatar_Gist_Keep_Legacy_Format = "GIST_AVATAR_KEEP_LEGACY_FORMAT";
        public static string Registry_Github_Use_Automation = "GITHUB_USE_AUTOMATION";
        public const string Registry_Github_Gist_PAT = "GITHUB_GIST_PAT";
        public const string Registry_Github_Gist_ID = "GITHUB_GIST_ID";

        public const string Avatar_Alert_Key = "Avatar";
        public const string Group_Alert_Key = "Group";
        public const string Profile_Alert_Key = "Profile";
        public const string Sound_Alert_Key = "Sound";
        public const string Color_Alert_Key = "Color";

        // Highlight class color registry keys
        public const string Registry_HighlightClass_Normal_Background = "HIGHLIGHT_NORMAL_BG";
        public const string Registry_HighlightClass_Normal_Foreground = "HIGHLIGHT_NORMAL_FG";
        public const string Registry_HighlightClass_Friend_Background = "HIGHLIGHT_FRIEND_BG";
        public const string Registry_HighlightClass_Friend_Foreground = "HIGHLIGHT_FRIEND_FG";
        public const string Registry_HighlightClass_Class01_Background = "HIGHLIGHT_CLASS01_BG";
        public const string Registry_HighlightClass_Class01_Foreground = "HIGHLIGHT_CLASS01_FG";
        public const string Registry_HighlightClass_Class02_Background = "HIGHLIGHT_CLASS02_BG";
        public const string Registry_HighlightClass_Class02_Foreground = "HIGHLIGHT_CLASS02_FG";
        public const string Registry_HighlightClass_Class03_Background = "HIGHLIGHT_CLASS03_BG";
        public const string Registry_HighlightClass_Class03_Foreground = "HIGHLIGHT_CLASS03_FG";
        public const string Registry_HighlightClass_Class04_Background = "HIGHLIGHT_CLASS04_BG";
        public const string Registry_HighlightClass_Class04_Foreground = "HIGHLIGHT_CLASS04_FG";
        public const string Registry_HighlightClass_Staff_Background = "HIGHLIGHT_STAFF_BG";
        public const string Registry_HighlightClass_Staff_Foreground = "HIGHLIGHT_STAFF_FG";
        public const string Registry_HighlightClass_Selected_Background = "HIGHLIGHT_SELECTED_BG";
        public const string Registry_HighlightClass_Selected_Foreground = "HIGHLIGHT_SELECTED_FG";
        public const string Registry_HighlightClass_MouseOver_Background = "HIGHLIGHT_MOUSEOVER_BG";
        public const string Registry_HighlightClass_MouseOver_Foreground = "HIGHLIGHT_MOUSEOVER_FG";

        // Default highlight class colors
        public const string Default_HighlightClass_Normal_Background = "#FF1E1E1E";
        public const string Default_HighlightClass_Normal_Foreground = "#FFE6E6E6";
        public const string Default_HighlightClass_Friend_Background = "#FF1E1E1E";
        public const string Default_HighlightClass_Friend_Foreground = "LightGreen";
        public const string Default_HighlightClass_Class01_Background = "Yellow";
        public const string Default_HighlightClass_Class01_Foreground = "Black";
        public const string Default_HighlightClass_Class02_Background = "Red";
        public const string Default_HighlightClass_Class02_Foreground = "Yellow";
        public const string Default_HighlightClass_Class03_Background = "Purple";
        public const string Default_HighlightClass_Class03_Foreground = "Yellow";
        public const string Default_HighlightClass_Class04_Background = "Black";
        public const string Default_HighlightClass_Class04_Foreground = "Yellow";
        public const string Default_HighlightClass_Staff_Background = "Green";
        public const string Default_HighlightClass_Staff_Foreground = "Black";
        public const string Default_HighlightClass_Selected_Background = "#FF464670";
        public const string Default_HighlightClass_Selected_Foreground = "#FFC8C881";
        public const string Default_HighlightClass_MouseOver_Background = "#FF464670";
        public const string Default_HighlightClass_MouseOver_Foreground = "#FFC8C881";

        public const string Registry_Discovered_Avatar_Caching = "DISCOVERED_AVATAR_CACHING";
        public const string Registry_Moderated_Avatar_Caching = "MODERATED_AVATAR_CACHING";
        public const string Registry_Discovered_Group_Caching = "DISCOVERED_GROUP_CACHING";

        public const string Registry_AI_MCP_Server_Enabled = "AI_MCP_SERVER_ENABLED";
        public const string Registry_AI_MCP_Server_Port = "AI_MCP_SERVER_PORT";
        public const string Default_AI_MCP_Server_Port = "7575";

        public const string Registry_AI_MCP_Stdio_Enabled = "AI_MCP_STDIO_ENABLED";
        public const string Registry_AI_MCP_Http_Enabled = "AI_MCP_HTTP_ENABLED";


        public const string Registry_OmniVoice_Enabled = "OMNIVOICE_ENABLED";
        public const string Registry_OmniVoice_Endpoint = "OMNIVOICE_ENDPOINT";
        public const string Registry_OmniVoice_VoiceCloneProfile = "OMNIVOICE_VOICE_CLONE_PROFILE";
        public const string Registry_OmniVoice_AudioSampleRate = "OMNIVOICE_AUDIO_SAMPLE_RATE";
        public const string OMNIVOICE_DEFAULT_PROFILE = "Jarvis";


        public const string Registry_OSC_Enabled = "OSC_ENABLED";
        public const string Registry_OSC_Endpoint = "OSC_ENDPOINT";
        public const string Registry_OSC_Port = "OSC_PORT";

        public const string Registry_Sound_Enabled = "SOUND_ENABLED";

        public const string AI_EVALUATION_SEXUAL = "Explicit Sexual";
        public const string AI_EVALUATION_HATE = "Harassment & Bullying";
        public const string AI_EVALUATION_SELFHARM = "Self Harm";
        public const string AI_EVALUATION_OK = "OK";
        public const string AI_EVALUATION_NOT_AVAILABLE = "Not Available";
        public const string AI_EVALUATION_INVALID_RESPONSE = "Invalid Response";

        public const string Registry_XSOverlay_Level = "XS_OVERLAY_LEVEL";
        public const string XSOverlay_Level_None = "None";


        public const string SYSTEM_USER_TRUST_PROBABLE_TROLL = "system_probable_troll";
        public const string SYSTEM_USER_TRUST_TROLL = "system_troll";
        public const string SYSTEM_USER_TRUST_BASIC = "system_trust_basic";
        public const string SYSTEM_USER_TRUST_KNOWN = "system_trust_known";
        public const string SYSTEM_USER_TRUST_TRUSTED = "system_trust_trusted";
        public const string SYSTEM_USER_TRUST_VETERAN = "system_trust_veteran";

        public const int ZINDEX_LEVEL_NORMAL = 0;
        public const int ZINDEX_LEVEL_OVERLAY = 1000;
        public const int ZINDEX_LEVEL_REPORT_OVERLAY = 1010;
        public const int ZINDEX_LEVEL_MESSAGE_OVERLAY = 1050;

        public const int IMAGE_EVALUATION_PRIORITY_STICKER = 20;
        public const int IMAGE_EVALUATION_PRIORITY_PRINT = 25;

        public const string TEXT_NO_AI_EVALUATION = "No AI Evaluation.";

        public static AlertTypeEnum AlertTypeEnumFromString(string alertType)
        {
            return alertType switch
            {
                "Watch" => AlertTypeEnum.Watch,
                "Nuisance" => AlertTypeEnum.Nuisance,
                "Crasher" => AlertTypeEnum.Crasher,
                _ => AlertTypeEnum.None
            };
        }
    }
}

using NLog;
using Tailgrab.Common;
using Tailgrab.Models;
using VRChat.API.Model;

namespace Tailgrab.MCP.Tools
{
    internal class SpeakResult : McpToolBase
    {
        protected static readonly Logger logger = LogManager.GetCurrentClassLogger();
        public override string Name => "speak_result";
        public override string Description => "Synthesises speech from the provided text to the user selected output devices.";
        public override object InputSchema => new
        {
            type = "object",
            properties = new
            {
                speech = new
                {
                    type = "string",
                    description = "The text to be synthesized into speech"
                }
            },
            required = new[] { "speech" }
        };
        private readonly ServiceRegistry _serviceRegistry;

        public SpeakResult(ServiceRegistry serviceRegistry) : base(serviceRegistry)
        {
            _serviceRegistry = serviceRegistry;
        }

        public override async Task<McpToolResult> ExecuteAsync(Dictionary<string, object> arguments, CancellationToken cancellationToken = default)
        {
            await Task.Delay(0, cancellationToken);

            try
            {
                string speech = arguments.ContainsKey("speech") ? arguments["speech"].ToString() ?? "" : "";

                _serviceRegistry.SendTTSEvent(speech);
                logger.Info("SpeakResult tool executed successfully for speech: {0}", speech);

                return McpToolResult.FromSuccess("speech synthesized successfully");
            }
            catch (Exception ex)
            {
                logger.Error(ex, "An error occurred while executing the SpeakResult tool.");
                return McpToolResult.FromError($"An error occurred while executing the tool: {ex.Message}");
            }
        }
    }
}

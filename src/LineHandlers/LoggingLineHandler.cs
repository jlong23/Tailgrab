using Tailgrab.Common;
using VRChat.API.Model;

namespace Tailgrab.LineHandler;

public class LoggingLineHandler : AbstractLineHandler
{
    public LoggingLineHandler(string matchPattern, ServiceRegistry serviceRegistry) : base(matchPattern, serviceRegistry)
    {
    }

    public override bool HandleLine(string line)
    {
        if (regex.IsMatch(line))
        {
            TextToLog(LogLevel.Info, line, true, COLOR_PREFIX);

            return true;
        }
        return false;
    }
}
using NLog;
using System.Text.RegularExpressions;
using Tailgrab.Actions;
using Tailgrab.Common;

namespace Tailgrab.LineHandler
{
    public interface ILineHandler
    {
        void AddAction(IAction action);

        bool HandleLine(string line);

        void LogOutputColor(AnsiColor color);
    }


    public abstract class AbstractLineHandler : ILineHandler
    {
        private string _Pattern;

        protected ServiceRegistry _serviceRegistry;


        public virtual string Pattern
        {
            get
            {
                return _Pattern;
            }
            set
            {
                _Pattern = value;
                regex = new Regex(_Pattern);
            }
        }

        public virtual ServiceRegistry ServiceRegistry
        {
            get
            {
                return _serviceRegistry;
            }
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException("ServiceRegistry cannot be null");
                }
                _serviceRegistry = value;
            }
        }

        protected Regex regex;
        public List<IAction> Actions = new List<IAction>();
        public bool LogOutput { get; set; } = true;
        public AnsiColor LogOutputColor { get; set; } = AnsiColor.White; // Default to white
        public string COLOR_PREFIX => LogOutputColor.GetAnsiEscape();
        public static readonly AnsiColor LogOutputColor_RESET = AnsiColor.Reset;
        public string COLOR_RESET => LogOutputColor_RESET.GetAnsiEscape();
        public static Logger logger = LogManager.GetCurrentClassLogger();


        protected AbstractLineHandler(string matchPattern, ServiceRegistry serviceRegistry)
        {
            _Pattern = matchPattern;
            regex = new Regex(_Pattern);
            _serviceRegistry = serviceRegistry ?? throw new ArgumentNullException("ServiceRegistry cannot be null");
        }


        public abstract bool HandleLine(string line);

        public void AddAction(IAction action)
        {
            Actions.Add(action);
        }

        protected void ExecuteActions(Dictionary<string, string> content)
        {
            foreach (IAction? action in Actions)
            {
                if(action == null)
                {
                    logger.Warn("Action is null, skipping execution.");
                    continue;
                }
                else
                {
                    logger.Debug(action.ToString() ?? "Action description is null");
                    action.PerformAction(content, _serviceRegistry);
                }
            }
        }

        void ILineHandler.LogOutputColor(AnsiColor color)
        {
            LogOutputColor = color;
        }

        public void TextToLog(LogLevel level, string text, bool ansi, string ansiPrefix )
        {
            if (LogOutput)
            {
                if( string.IsNullOrEmpty(text))
                {
                    return;
                }

                if(string.IsNullOrEmpty(ansiPrefix))
                {
                    ansiPrefix = COLOR_PREFIX;
                }

                string formatedText = $"{(ansi ? ansiPrefix : string.Empty)}{text}{(ansi ? COLOR_RESET : string.Empty)}";

                switch (level)
                {
                    case LogLevel.Info:
                        logger.Info(formatedText);
                        break;
                    case LogLevel.Warn:
                        logger.Warn(formatedText);
                        break;
                    case LogLevel.Error:
                        logger.Error(formatedText);
                        break;
                    case LogLevel.Debug:
                        logger.Debug(formatedText);
                        break;
                }
            }
        }
    }

    public enum LogLevel
    {
        Info,
        Warn,
        Error,
        Debug
    }

}

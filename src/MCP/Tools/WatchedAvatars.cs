using Tailgrab.Common;
using Tailgrab.Models;

namespace Tailgrab.MCP.Tools
{
    /// <summary>
    /// Tool to retrieve watched avatars with pagination and AlertType filtering.
    /// Supports filtering by AlertType (Watch, Nuisance, Crasher) and provides
    /// paginated results with category counts.
    /// </summary>
    public class WatchedAvatars : McpToolBase
    {
        public override string Name => "watched_avatars";
        public override string Description => "Returns the list of watched avatars with pagination and filtering by alert type";
        public override object InputSchema => new
        {
            type = "object",
            properties = new
            {
                page = new
                {
                    type = "integer",
                    description = "Page number (1-based, default: 1)",
                    minimum = 1
                },
                pageSize = new
                {
                    type = "integer",
                    description = "Number of records per page (default: 25, max: 100)",
                    minimum = 1,
                    maximum = 100
                },
                alertType = new
                {
                    type = "string",
                    description = "Filter by alert type: 'Watch', 'Nuisance', or 'Crasher' (optional)",
                    @enum = new[] { "Watch", "Nuisance", "Crasher" }
                }
            },
            required = new string[] { }
        };

        private readonly ServiceRegistry _serviceRegistry;

        public WatchedAvatars(ServiceRegistry serviceRegistry) : base(serviceRegistry)
        {
            _serviceRegistry = serviceRegistry;
        }

        public override async Task<McpToolResult> ExecuteAsync(Dictionary<string, object> arguments, CancellationToken cancellationToken = default)
        {
            await Task.Delay(0, cancellationToken);
            TailgrabDBContext dbContext = _serviceRegistry.GetDBContext();

            // Extract and validate pagination parameters
            int page = ExtractIntParameter(arguments, "page", 1);
            int pageSize = ExtractIntParameter(arguments, "pageSize", 25);
            pageSize = Math.Min(Math.Max(pageSize, 1), 100); // Clamp to 1-100

            // Extract and validate alert type filter
            string? alertTypeFilter = ExtractStringParameter(arguments, "alertType", null);

            // Get all avatars
            var allAvatars = dbContext.AvatarInfos.AsEnumerable().ToList();

            // Calculate category counts (before filtering)
            var categoryCounts = new
            {
                watch = allAvatars.Count(a => a.AlertType == AlertTypeEnum.Watch),
                nuisance = allAvatars.Count(a => a.AlertType == AlertTypeEnum.Nuisance),
                crasher = allAvatars.Count(a => a.AlertType == AlertTypeEnum.Crasher),
                total = allAvatars.Count
            };

            // Apply alert type filter if specified
            var filteredAvatars = allAvatars;
            if (!string.IsNullOrWhiteSpace(alertTypeFilter))
            {
                var filterEnum = Enum.TryParse<AlertTypeEnum>(alertTypeFilter, ignoreCase: true, out var result)
                    ? result
                    : AlertTypeEnum.None;

                filteredAvatars = allAvatars.Where(a => a.AlertType == filterEnum).ToList();
            }

            // Sort by most recently created
            var sortedAvatars = filteredAvatars
                .OrderByDescending(a => a.CreatedAt)
                .ToList();

            // Calculate pagination
            int totalItems = sortedAvatars.Count;
            int totalPages = (totalItems + pageSize - 1) / pageSize;
            page = Math.Max(1, Math.Min(page, totalPages > 0 ? totalPages : 1)); // Clamp page to valid range

            int skip = (page - 1) * pageSize;
            var pageItems = sortedAvatars
                .Skip(skip)
                .Take(pageSize)
                .Select(a => new
                {
                    id = a.AvatarId,
                    name = a.AvatarName,
                    alert_level = a.AlertType.ToString(),
                    created_at = a.CreatedAt
                })
                .ToList();

            var response = new
            {
                timestamp = DateTime.UtcNow,
                application = "Tailgrab",
                version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown",
                pagination = new
                {
                    current_page = page,
                    page_size = pageSize,
                    total_items = totalItems,
                    total_pages = totalPages,
                    has_next_page = page < totalPages,
                    has_previous_page = page > 1
                },
                categories = categoryCounts,
                filter = new
                {
                    applied = !string.IsNullOrWhiteSpace(alertTypeFilter),
                    alert_type = alertTypeFilter
                },
                environment = new
                {
                    total_avatars = categoryCounts.total,
                    recently_updated_avatars = pageItems
                }
            };

            return McpToolResult.FromSuccess(response);
        }

        /// <summary>
        /// Extracts an integer parameter from the arguments dictionary with a default value.
        /// </summary>
        private int ExtractIntParameter(Dictionary<string, object> arguments, string key, int defaultValue)
        {
            if (arguments == null || !arguments.TryGetValue(key, out var value))
                return defaultValue;

            return value switch
            {
                int i => i,
                string s => int.TryParse(s, out var parsed) ? parsed : defaultValue,
                _ => defaultValue
            };
        }

        /// <summary>
        /// Extracts a string parameter from the arguments dictionary with a default value.
        /// </summary>
        private string? ExtractStringParameter(Dictionary<string, object> arguments, string key, string? defaultValue)
        {
            if (arguments == null || !arguments.TryGetValue(key, out var value))
                return defaultValue;

            return value?.ToString() ?? defaultValue;
        }
    }
}


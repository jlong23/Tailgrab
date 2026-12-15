using Tailgrab.Common;
using Tailgrab.Models;

namespace Tailgrab.MCP.Tools
{
    /// <summary>
    /// Tool to retrieve watched groups with pagination and AlertType filtering.
    /// Supports filtering by AlertType (Watch, Nuisance, Crasher) and provides
    /// paginated results with category counts.
    /// </summary>
    public class WatchedGroups : McpToolBase
    {
        public override string Name => "watched_groups";
        public override string Description => "Returns the list of watched groups with pagination and filtering by alert type";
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

        public WatchedGroups(ServiceRegistry serviceRegistry) : base(serviceRegistry)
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

            // Get all groups
            var allGroups = dbContext.GroupInfos.AsEnumerable().ToList();

            // Calculate category counts (before filtering)
            var categoryCounts = new
            {
                watch = allGroups.Count(g => g.AlertType == AlertTypeEnum.Watch),
                nuisance = allGroups.Count(g => g.AlertType == AlertTypeEnum.Nuisance),
                crasher = allGroups.Count(g => g.AlertType == AlertTypeEnum.Crasher),
                total = allGroups.Count
            };

            // Apply alert type filter if specified
            var filteredGroups = allGroups;
            if (!string.IsNullOrWhiteSpace(alertTypeFilter))
            {
                var filterEnum = Enum.TryParse<AlertTypeEnum>(alertTypeFilter, ignoreCase: true, out var result)
                    ? result
                    : AlertTypeEnum.None;

                filteredGroups = allGroups.Where(g => g.AlertType == filterEnum).ToList();
            }

            // Sort by most recently created
            var sortedGroups = filteredGroups
                .OrderByDescending(g => g.CreatedAt)
                .ToList();

            // Calculate pagination
            int totalItems = sortedGroups.Count;
            int totalPages = (totalItems + pageSize - 1) / pageSize;
            page = Math.Max(1, Math.Min(page, totalPages > 0 ? totalPages : 1)); // Clamp page to valid range

            int skip = (page - 1) * pageSize;
            var pageItems = sortedGroups
                .Skip(skip)
                .Take(pageSize)
                .Select(g => new
                {
                    id = g.GroupId,
                    name = g.GroupName,
                    alert_level = g.AlertType.ToString(),
                    created_at = g.CreatedAt    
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
                    total_groups = categoryCounts.total,
                    recently_updated_groups = pageItems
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


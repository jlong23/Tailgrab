using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NLog;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tailgrab.Common;
using Tailgrab.MCP.Services;
using Tailgrab.MCP.Tools;

namespace Tailgrab.MCP;

/// <summary>
/// MCP Server that exposes tools via HTTP transport on port 7575 using ASP.NET Core Kestrel.
/// Accessible from the local network.
/// </summary>
public class McpServer : IToolExecutor, IMcpServerHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private ServiceRegistry? _serviceRegistry;
    private IServiceProvider? _serviceProvider;
    private WebApplication? _webApplication;
    private CancellationTokenSource? _cancellationTokenSource;
    private Dictionary<string, Type>? _toolRegistry;


    public bool EnableMCPServer
    {
        get
        {
            return ConfigStore.GetStoredKeyBool(CommonConst.Registry_AI_MCP_Server_Enabled, false);
        }

        set
        {
            ConfigStore.PutStoredKeyBool(CommonConst.Registry_AI_MCP_Server_Enabled, value);
        }
    }

    public bool EnableHttpTransport
    {
        get
        {
            return ConfigStore.GetStoredKeyBool(CommonConst.Registry_AI_MCP_Http_Enabled, true);
        }

        set
        {
            ConfigStore.PutStoredKeyBool(CommonConst.Registry_AI_MCP_Http_Enabled, value);
        }
    }

    public int Port
    {
        get
        {
            string? portString = ConfigStore.GetStoredKeyString(CommonConst.Registry_AI_MCP_Server_Port) ?? CommonConst.Default_AI_MCP_Server_Port;
            return Int32.Parse(portString);
        }

        set
        {
            ConfigStore.PutStoredKeyString(CommonConst.Registry_AI_MCP_Server_Port, value.ToString());
        }
    }

    public bool IsRunning { get; private set; } = false;

    public McpServer(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    /// <summary>
    /// Initializes the MCP server with the service registry.
    /// </summary>
    public void Initialize(ServiceRegistry serviceRegistry)
    {
        _serviceRegistry = serviceRegistry;
        DiscoverTools();
    }

    /// <summary>
    /// Starts the MCP server with configured transports (HTTP, Stdio, or both).
    /// </summary>
    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!EnableMCPServer)
        {
            return Task.Delay(1000);
        }

        return Task.Run(async () => await RunAsync(cancellationToken), cancellationToken);
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

            var tasks = new List<Task>();

            // Start HTTP transport if enabled
            if (EnableHttpTransport)
            {
                tasks.Add(RunHttpServerAsync(_cancellationTokenSource.Token));
            }
            else
            {
                Logger.Info("HTTP MCP transport disabled");
            }

            // Start Stdio transport if enabled
            if (new StdioMcpServer(this).EnableStdioMCP)
            {
                var stdioServer = new StdioMcpServer(this);
                tasks.Add(stdioServer.StartAsync(_cancellationTokenSource.Token));
            }

            if (tasks.Count == 0)
            {
                Logger.Warn("No MCP transports enabled (HTTP and Stdio both disabled)");
                return;
            }

            IsRunning = true;
            await Task.WhenAny(tasks);
        }
        catch (OperationCanceledException)
        {
            Logger.Info("MCP Server shutdown requested");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "MCP Server error");
        }
        finally
        {
            IsRunning = false;
            if (_webApplication != null)
            {
                await _webApplication.DisposeAsync();
            }
            _cancellationTokenSource?.Dispose();
        }
    }

    private async Task RunHttpServerAsync(CancellationToken cancellationToken)
    {
        try
        {
            var builder = WebApplication.CreateBuilder();

            builder.WebHost.ConfigureKestrel(options =>
            {
                options.ListenAnyIP(Port);
            });

            builder.Services.AddSingleton(_serviceRegistry ?? throw new InvalidOperationException("ServiceRegistry not initialized"));
            if (_serviceProvider != null)
            {
                builder.Services.AddSingleton(_serviceProvider);
            }

            _webApplication = builder.Build();

            _webApplication.MapPost("/", HandleJsonRpcAsync);
            _webApplication.MapPost("/rpc", HandleJsonRpcAsync);
            _webApplication.MapGet("/", HandleStatusAsync);
            _webApplication.MapGet("/tools", HandleToolsListAsync);
            _webApplication.MapGet("/openapi.json", HandleOpenAIConfigAsync);

            // Add dynamic REST endpoints for each tool (OpenAPI compatibility)
            MapToolEndpoints(_webApplication);

            Logger.Info($"Starting MCP HTTP Server on port {Port}...");
            Logger.Info($"Access via: http://<your-machine-ip>:{Port}/");

            using (_cancellationTokenSource)
            {
                await _webApplication.RunAsync();
            }
        }
        catch (OperationCanceledException)
        {
            Logger.Info("MCP HTTP Server shutdown requested");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "MCP HTTP Server error");
        }
    }

    private async Task HandleStatusAsync(HttpContext context)
    {
        var response = new { status = "MCP Server running (JSON-RPC 2.0)" };
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(response);
    }

    private async Task HandleToolsListAsync(HttpContext context)
    {
        try
        {
            var tools = GetAvailableToolsList();
            await context.Response.WriteAsJsonAsync(new { tools = tools.Select(t => new { t.Name, t.Description }) });
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error listing tools");
            context.Response.StatusCode = 500;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
        }
    }

    private async Task HandleOpenAIConfigAsync(HttpContext context)
    {
        try
        {
            var tools = GetAvailableToolsList();
            var (protocolVersion, serverName, serverVersion) = ((IMcpServerHandler)this).GetServerInfo();

            // Build OpenAPI spec using JsonDocument for dynamic paths/schemas
            var openApiObj = new Dictionary<string, object>
            {
                ["openapi"] = "3.0.0",
                ["info"] = new Dictionary<string, object>
                {
                    ["title"] = serverName,
                    ["version"] = serverVersion,
                    ["description"] = "MCP Server providing tool execution capabilities"
                },
                ["servers"] = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["url"] = $"http://localhost:{Port}",
                        ["description"] = "Local MCP Server"
                    }
                }
            };

            // Build paths
            var paths = new Dictionary<string, object>();

            paths["/tools/call"] = new Dictionary<string, object>
            {
                ["post"] = new Dictionary<string, object>
                {
                    ["summary"] = "Execute a tool",
                    ["operationId"] = "callTool",
                    ["requestBody"] = new Dictionary<string, object>
                    {
                        ["required"] = true,
                        ["content"] = new Dictionary<string, object>
                        {
                            ["application/json"] = new Dictionary<string, object>
                            {
                                ["schema"] = new Dictionary<string, object>
                                {
                                    ["type"] = "object",
                                    ["properties"] = new Dictionary<string, object>
                                    {
                                        ["name"] = new Dictionary<string, object> { ["type"] = "string", ["description"] = "Tool name" },
                                        ["arguments"] = new Dictionary<string, object> { ["type"] = "object", ["description"] = "Tool arguments" }
                                    },
                                    ["required"] = new[] { "name" }
                                }
                            }
                        }
                    },
                    ["responses"] = new Dictionary<string, object>
                    {
                        ["200"] = new Dictionary<string, object>
                        {
                            ["description"] = "Tool executed successfully",
                            ["content"] = new Dictionary<string, object>
                            {
                                ["application/json"] = new Dictionary<string, object>
                                {
                                    ["schema"] = new Dictionary<string, object> { ["type"] = "object" }
                                }
                            }
                        },
                        ["500"] = new Dictionary<string, object>
                        {
                            ["description"] = "Server error"
                        }
                    }
                }
            };

            paths["/tools"] = new Dictionary<string, object>
            {
                ["get"] = new Dictionary<string, object>
                {
                    ["summary"] = "List available tools",
                    ["operationId"] = "listTools",
                    ["responses"] = new Dictionary<string, object>
                    {
                        ["200"] = new Dictionary<string, object>
                        {
                            ["description"] = "List of available tools",
                            ["content"] = new Dictionary<string, object>
                            {
                                ["application/json"] = new Dictionary<string, object>
                                {
                                    ["schema"] = new Dictionary<string, object>
                                    {
                                        ["type"] = "object",
                                        ["properties"] = new Dictionary<string, object>
                                        {
                                            ["tools"] = new Dictionary<string, object>
                                            {
                                                ["type"] = "array",
                                                ["items"] = new Dictionary<string, object>
                                                {
                                                    ["type"] = "object",
                                                    ["properties"] = new Dictionary<string, object>
                                                    {
                                                        ["name"] = new Dictionary<string, object> { ["type"] = "string" },
                                                        ["description"] = new Dictionary<string, object> { ["type"] = "string" },
                                                        ["inputSchema"] = new Dictionary<string, object> { ["type"] = "object" }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            };

            openApiObj["paths"] = paths;

            // Add individual tool endpoints to paths (for OpenAPI clients)
            var individualToolsPath = new Dictionary<string, object>();
            foreach (var tool in tools)
            {
                var toolPath = $"/{tool.Name}";
                var toolSchemaKey = tool.Name.Replace("/", "_").Replace("-", "_");

                individualToolsPath[toolPath] = new Dictionary<string, object>
                {
                    ["get"] = new Dictionary<string, object>
                    {
                        ["summary"] = $"Execute {tool.Name} tool",
                        ["description"] = tool.Description,
                        ["operationId"] = tool.Name,
                        ["parameters"] = BuildParametersFromSchema(tool.InputSchema),
                        ["responses"] = new Dictionary<string, object>
                        {
                            ["200"] = new Dictionary<string, object>
                            {
                                ["description"] = "Tool executed successfully",
                                ["content"] = new Dictionary<string, object>
                                {
                                    ["application/json"] = new Dictionary<string, object>
                                    {
                                        ["schema"] = new Dictionary<string, object> { ["type"] = "object" }
                                    }
                                }
                            },
                            ["400"] = new Dictionary<string, object>
                            {
                                ["description"] = "Invalid request"
                            },
                            ["500"] = new Dictionary<string, object>
                            {
                                ["description"] = "Server error"
                            }
                        }
                    },
                    ["post"] = new Dictionary<string, object>
                    {
                        ["summary"] = $"Execute {tool.Name} tool",
                        ["description"] = tool.Description,
                        ["operationId"] = $"{tool.Name}_post",
                        ["requestBody"] = new Dictionary<string, object>
                        {
                            ["required"] = false,
                            ["content"] = new Dictionary<string, object>
                            {
                                ["application/json"] = new Dictionary<string, object>
                                {
                                    ["schema"] = tool.InputSchema
                                }
                            }
                        },
                        ["responses"] = new Dictionary<string, object>
                        {
                            ["200"] = new Dictionary<string, object>
                            {
                                ["description"] = "Tool executed successfully",
                                ["content"] = new Dictionary<string, object>
                                {
                                    ["application/json"] = new Dictionary<string, object>
                                    {
                                        ["schema"] = new Dictionary<string, object> { ["type"] = "object" }
                                    }
                                }
                            },
                            ["400"] = new Dictionary<string, object>
                            {
                                ["description"] = "Invalid request"
                            },
                            ["500"] = new Dictionary<string, object>
                            {
                                ["description"] = "Server error"
                            }
                        }
                    }
                };
            }

            // Merge individual tool paths into main paths
            foreach (var toolPath in individualToolsPath)
            {
                paths[toolPath.Key] = toolPath.Value;
            }

            openApiObj["paths"] = paths;

            // Build components/schemas
            var schemas = new Dictionary<string, object>
            {
                ["Error"] = new Dictionary<string, object>
                {
                    ["type"] = "object",
                    ["properties"] = new Dictionary<string, object>
                    {
                        ["code"] = new Dictionary<string, object> { ["type"] = "integer" },
                        ["message"] = new Dictionary<string, object> { ["type"] = "string" }
                    },
                    ["required"] = new[] { "code", "message" }
                }
            };

            // Add tool-specific schemas
            foreach (var tool in tools)
            {
                var schemaKey = tool.Name.Replace("/", "_").Replace("-", "_");
                schemas[schemaKey] = tool.InputSchema;
            }

            openApiObj["components"] = new Dictionary<string, object>
            {
                ["schemas"] = schemas
            };

            // Add MCP-specific extension
            openApiObj["x-mcp"] = new Dictionary<string, object>
            {
                ["protocolVersion"] = protocolVersion,
                ["capabilities"] = new Dictionary<string, object>
                {
                    ["tools"] = new Dictionary<string, object> { ["listChanged"] = false }
                },
                ["tools"] = tools
            };

            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(openApiObj);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error generating OpenAI config");
            context.Response.StatusCode = 500;
            await context.Response.WriteAsJsonAsync(new { error = ex.Message });
        }
    }

    /// <summary>
    /// Converts a tool's input schema into OpenAPI parameters for GET requests.
    /// </summary>
    private List<object> BuildParametersFromSchema(object inputSchema)
    {
        var parameters = new List<object>();

        if (inputSchema is Dictionary<string, object> schemaDic)
        {
            if (schemaDic.TryGetValue("properties", out var propsObj) && propsObj is Dictionary<string, object> props)
            {
                foreach (var prop in props)
                {
                    parameters.Add(new Dictionary<string, object>
                    {
                        ["name"] = prop.Key,
                        ["in"] = "query",
                        ["required"] = false,
                        ["schema"] = new Dictionary<string, object> { ["type"] = "string" }
                    });
                }
            }
        }

        return parameters;
    }

    private async Task HandleJsonRpcAsync(HttpContext context)
    {
        try
        {
            using var reader = new StreamReader(context.Request.Body);
            string requestBody = await reader.ReadToEndAsync();

            if (string.IsNullOrWhiteSpace(requestBody))
            {
                context.Response.StatusCode = 400;
                var errorResponse = new JsonRpcResponse
                {
                    Error = JsonRpcError.InvalidRequest("Empty request body"),
                    Id = null
                };
                await RespondJsonRpcAsync(context, 400, errorResponse);
                return;
            }

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            JsonRpcRequest? jsonRpcRequest;

            try
            {
                jsonRpcRequest = JsonSerializer.Deserialize<JsonRpcRequest>(requestBody, options);
            }
            catch (JsonException ex)
            {
                var errorResponse = new JsonRpcResponse
                {
                    Error = JsonRpcError.InvalidRequest($"Invalid JSON: {ex.Message}"),
                    Id = null
                };
                await RespondJsonRpcAsync(context, 400, errorResponse);
                return;
            }

            if (jsonRpcRequest == null || string.IsNullOrWhiteSpace(jsonRpcRequest.Method))
            {
                var errorResponse = new JsonRpcResponse
                {
                    Error = JsonRpcError.InvalidRequest("Missing method"),
                    Id = null
                };
                await RespondJsonRpcAsync(context, 400, errorResponse);
                return;
            }

            Logger.Info($"JSON-RPC Method: {jsonRpcRequest.Method}");

            JsonRpcResponse response = jsonRpcRequest.Method switch
            {
                "initialize" => await HandleInitializeAsync(jsonRpcRequest),
                "tools/list" => await HandleToolsListJsonRpcAsync(jsonRpcRequest),
                "tools/call" => await HandleToolsCallAsync(jsonRpcRequest),
                _ => new JsonRpcResponse
                {
                    Error = JsonRpcError.MethodNotFound(jsonRpcRequest.Method),
                    Id = jsonRpcRequest.Id
                }
            };

            await RespondJsonRpcAsync(context, response.Error != null ? 400 : 200, response);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error handling JSON-RPC request");
            var errorResponse = new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError(ex.Message),
                Id = null
            };
            await RespondJsonRpcAsync(context, 500, errorResponse);
        }
    }

    private async Task<JsonRpcResponse> HandleInitializeAsync(JsonRpcRequest request)
    {
        try
        {
            var protocolVersion = "2024-11-05";
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";

            var result = new InitializeResult
            {
                ProtocolVersion = protocolVersion,
                Capabilities = new ServerCapabilities
                {
                    Tools = new ToolsCapability { ListChanged = false }
                },
                ServerInfo = new ServerInfo
                {
                    Name = "Tailgrab",
                    Version = version
                }
            };

            Logger.Info($"MCP Initialize: protocol={protocolVersion}, server=Tailgrab v{version}");

            return new JsonRpcResponse
            {
                Result = result,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error handling initialize");
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to initialize: {ex.Message}"),
                Id = request.Id
            };
        }
    }

    private async Task<JsonRpcResponse> HandleToolsListJsonRpcAsync(JsonRpcRequest request)
    {
        try
        {
            var tools = GetAvailableToolsList();
            var response = new ToolsListResponse { Tools = tools };

            return new JsonRpcResponse
            {
                Result = response,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error listing tools");
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to list tools: {ex.Message}"),
                Id = request.Id
            };
        }
    }

    private async Task<JsonRpcResponse> HandleToolsCallAsync(JsonRpcRequest request)
    {
        try
        {
            if (request.Params == null)
            {
                return new JsonRpcResponse
                {
                    Error = JsonRpcError.InvalidParams("Missing params"),
                    Id = request.Id
                };
            }

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var paramsJson = JsonSerializer.Serialize(request.Params);
            var toolParams = JsonSerializer.Deserialize<ToolCallParams>(paramsJson, options);

            if (toolParams == null || string.IsNullOrWhiteSpace(toolParams.Name))
            {
                return new JsonRpcResponse
                {
                    Error = JsonRpcError.InvalidParams("Missing tool name"),
                    Id = request.Id
                };
            }

            var result = await ExecuteToolByNameAsync(toolParams.Name, toolParams.Arguments ?? new());

            if (!result.Success)
            {
                return new JsonRpcResponse
                {
                    Error = JsonRpcError.ServerError(-32000, result.Error ?? "Tool execution failed"),
                    Id = request.Id
                };
            }

            var content = new List<ToolCallContent>
            {
                new() { Type = "text", Text = JsonSerializer.Serialize(result.Data) }
            };

            var response = new ToolCallResponse { Content = content };

            return new JsonRpcResponse
            {
                Result = response,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error calling tool");
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to execute tool: {ex.Message}"),
                Id = request.Id
            };
        }
    }

    private async Task<McpToolResult> ExecuteToolByNameAsync(string toolName, Dictionary<string, object> arguments)
    {
        try
        {
            Logger.Info($"Executing tool: {toolName}");

            if (_toolRegistry == null || !_toolRegistry.ContainsKey(toolName))
            {
                return McpToolResult.FromError($"Tool '{toolName}' not found");
            }

            var toolType = _toolRegistry[toolName];
            var tool = (IMcpTool?)ActivatorUtilities.CreateInstance(_serviceProvider, toolType);

            if (tool == null)
            {
                return McpToolResult.FromError($"Failed to instantiate tool '{toolName}'");
            }

            return await tool.ExecuteAsync(arguments);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error executing tool: {toolName}");
            return McpToolResult.FromError(ex.Message);
        }
    }

    // Explicit interface implementation for IToolExecutor
    Task<McpToolResult> IToolExecutor.ExecuteToolAsync(string toolName, Dictionary<string, object> arguments, CancellationToken cancellationToken)
    {
        return ExecuteToolByNameAsync(toolName, arguments);
    }

    // Explicit interface implementation for IMcpServerHandler
    List<McpToolDefinition> IMcpServerHandler.GetAvailableTools()
    {
        return GetAvailableToolsList();
    }

    async Task<Tools.McpToolResult> IMcpServerHandler.ExecuteToolAsync(string toolName, Dictionary<string, object> arguments, CancellationToken cancellationToken)
    {
        return await ExecuteToolByNameAsync(toolName, arguments);
    }

    (string, string, string) IMcpServerHandler.GetServerInfo()
    {
        var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "unknown";
        return ("2024-11-05", "Tailgrab", version);
    }

    private List<McpToolDefinition> GetAvailableToolsList()
    {
        DiscoverTools();

        var tools = new List<McpToolDefinition>();

        if (_toolRegistry == null || _toolRegistry.Count == 0)
            return tools;

        foreach (var kvp in _toolRegistry)
        {
            try
            {
                var tool = (IMcpTool?)ActivatorUtilities.CreateInstance(_serviceProvider, kvp.Value);
                if (tool != null)
                {
                    tools.Add(new McpToolDefinition
                    {
                        Name = tool.Name,
                        Description = tool.Description,
                        InputSchema = tool.InputSchema
                    });
                }
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Failed to instantiate tool {kvp.Value.Name} for schema retrieval");
            }
        }

        return tools;
    }

    private void DiscoverTools()
    {
        if (_toolRegistry != null)
            return;

        _toolRegistry = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var toolNamespace = "Tailgrab.MCP.Tools";
            var assembly = Assembly.GetExecutingAssembly();

            var toolTypes = assembly.GetTypes()
                .Where(t => !t.IsInterface && !t.IsAbstract &&
                           t.Namespace == toolNamespace &&
                           typeof(IMcpTool).IsAssignableFrom(t))
                .ToList();

            Logger.Debug($"Discovered {toolTypes.Count} MCP tools in namespace '{toolNamespace}'");

            foreach (var toolType in toolTypes)
            {
                try
                {
                    var tempInstance = (IMcpTool?)ActivatorUtilities.CreateInstance(_serviceProvider, toolType);
                    if (tempInstance != null)
                    {
                        _toolRegistry[tempInstance.Name] = toolType;
                        Logger.Info($"Registered tool: {tempInstance.Name} ({toolType.Name})");
                    }
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, $"Failed to register tool {toolType.Name}");
                }
            }

            if (_toolRegistry.Count > 0)
            {
                Logger.Info($"MCP Tool Registry initialized with {_toolRegistry.Count} tools: {string.Join(", ", _toolRegistry.Keys)}");
            }
            else
            {
                Logger.Warn("No MCP tools discovered");
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error during tool discovery");
        }
    }

    private async Task RespondJsonRpcAsync(HttpContext context, int statusCode, JsonRpcResponse response)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        string json = JsonSerializer.Serialize(response, options);
        await context.Response.WriteAsync(json);
    }

    /// <summary>
    /// Maps dynamic REST endpoints for each tool to support OpenAPI clients like open-webui.
    /// Each tool gets a GET endpoint at /{toolName} that internally calls the tools/call JSON-RPC method.
    /// </summary>
    private void MapToolEndpoints(WebApplication webApplication)
    {
        try
        {
            var tools = GetAvailableToolsList();

            foreach (var tool in tools)
            {
                var toolName = tool.Name;
                var endpoint = $"/{toolName}";

                // Map GET endpoint for each tool
                webApplication.MapGet(endpoint, async (HttpContext context) =>
                {
                    try
                    {
                        // Extract arguments from query string if present
                        var arguments = new Dictionary<string, object>();
                        foreach (var param in context.Request.Query)
                        {
                            // Skip reserved parameters
                            if (param.Key.Equals("format", StringComparison.OrdinalIgnoreCase))
                                continue;

                            arguments[param.Key] = param.Value.ToString();
                        }

                        var result = await ExecuteToolByNameAsync(toolName, arguments);

                        if (!result.Success)
                        {
                            context.Response.StatusCode = 400;
                            await context.Response.WriteAsJsonAsync(new { error = result.Error ?? "Tool execution failed" });
                            return;
                        }

                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsJsonAsync(new { success = true, data = result.Data });
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, $"Error executing tool {toolName} via REST endpoint");
                        context.Response.StatusCode = 500;
                        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
                    }
                });

                // Map POST endpoint for each tool (for clients that prefer POST)
                webApplication.MapPost(endpoint, async (HttpContext context) =>
                {
                    try
                    {
                        Dictionary<string, object>? arguments = null;

                        if (context.Request.ContentType?.Contains("application/json") == true)
                        {
                            using var reader = new StreamReader(context.Request.Body);
                            var json = await reader.ReadToEndAsync();
                            if (!string.IsNullOrWhiteSpace(json))
                            {
                                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                                arguments = JsonSerializer.Deserialize<Dictionary<string, object>>(json, options);
                            }
                        }

                        var result = await ExecuteToolByNameAsync(toolName, arguments ?? new());

                        if (!result.Success)
                        {
                            context.Response.StatusCode = 400;
                            await context.Response.WriteAsJsonAsync(new { error = result.Error ?? "Tool execution failed" });
                            return;
                        }

                        context.Response.ContentType = "application/json";
                        await context.Response.WriteAsJsonAsync(new { success = true, data = result.Data });
                    }
                    catch (Exception ex)
                    {
                        Logger.Error(ex, $"Error executing tool {toolName} via REST endpoint");
                        context.Response.StatusCode = 500;
                        await context.Response.WriteAsJsonAsync(new { error = ex.Message });
                    }
                });

                Logger.Debug($"Mapped REST endpoints: GET/POST /{toolName}");
            }

            Logger.Info($"Mapped REST endpoints for {tools.Count} tools");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error mapping tool endpoints");
        }
    }

    /// <summary>
    /// Requests graceful shutdown of the MCP server.
    /// </summary>
    public void Stop()
    {
        _cancellationTokenSource?.Cancel();
    }
}

using NLog;
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tailgrab.Common;
using Tailgrab.MCP.Tools;

namespace Tailgrab.MCP;

/// <summary>
/// MCP Server that exposes tools via stdio transport for local clients (ChatGPT, etc).
/// Communicates over stdin/stdout using the MCP protocol.
/// </summary>
public class StdioMcpServer
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IMcpServerHandler _handler;
    private readonly CancellationTokenSource _cancellationTokenSource = new();

    public bool IsRunning { get; private set; } = false;

    public bool EnableStdioMCP
    {
        get
        {
            return ConfigStore.GetStoredKeyBool(CommonConst.Registry_AI_MCP_Stdio_Enabled, false);
        }
        set
        {
            ConfigStore.PutStoredKeyBool(CommonConst.Registry_AI_MCP_Stdio_Enabled, value);
        }
    }

    public StdioMcpServer(IMcpServerHandler handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <summary>
    /// Starts the MCP server listening on stdio.
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!EnableStdioMCP)
        {
            return;
        }

        try
        {
            using var linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cancellationTokenSource.Token);
            IsRunning = true;
            Logger.Info("Starting MCP Stdio Server...");

            await RunAsync(linkedTokenSource.Token);
        }
        catch (OperationCanceledException)
        {
            Logger.Info("MCP Stdio Server shutdown requested");
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "MCP Stdio Server error");
        }
        finally
        {
            IsRunning = false;
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Console.OpenStandardInput());
        using var writer = new StreamWriter(Console.OpenStandardOutput());
        writer.AutoFlush = true;

        Logger.Info("MCP Stdio Server listening on stdin/stdout");

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var request = JsonSerializer.Deserialize<JsonRpcRequest>(line, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (request == null)
                    {
                        continue;
                    }

                    Logger.Debug($"Stdio MCP Request: {request.Method}");

                    var response = await HandleMcpRequestAsync(request, cancellationToken);
                    var responseJson = JsonSerializer.Serialize(response, new JsonSerializerOptions { WriteIndented = false, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull });
                    await writer.WriteLineAsync(responseJson);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Error processing stdio MCP request");
                    var errorResponse = new JsonRpcResponse
                    {
                        Error = JsonRpcError.InternalError(ex.Message),
                        Id = null
                    };
                    var errorJson = JsonSerializer.Serialize(errorResponse, new JsonSerializerOptions { WriteIndented = false });
                    await writer.WriteLineAsync(errorJson);
                }
            }
        }
        catch (EndOfStreamException)
        {
            Logger.Info("Stdio MCP connection closed");
        }
    }

    private async Task<JsonRpcResponse> HandleMcpRequestAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Method))
        {
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InvalidRequest("Missing method"),
                Id = request.Id
            };
        }

        Logger.Debug($"Handling MCP method: {request.Method}");

        return request.Method switch
        {
            "initialize" => await HandleInitializeAsync(request, cancellationToken),
            "tools/list" => HandleToolsListAsync(request),
            "tools/call" => await HandleToolsCallAsync(request, cancellationToken),
            _ => new JsonRpcResponse
            {
                Error = JsonRpcError.MethodNotFound(request.Method),
                Id = request.Id
            }
        };
    }

    private Task<JsonRpcResponse> HandleInitializeAsync(JsonRpcRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var (protocolVersion, serverName, serverVersion) = _handler.GetServerInfo();

            var result = new InitializeResult
            {
                ProtocolVersion = protocolVersion,
                Capabilities = new ServerCapabilities
                {
                    Tools = new ToolsCapability { ListChanged = false }
                },
                ServerInfo = new ServerInfo
                {
                    Name = serverName,
                    Version = serverVersion
                }
            };

            Logger.Info($"MCP Stdio Initialize: protocol={protocolVersion}, server={serverName} v{serverVersion}");

            return Task.FromResult(new JsonRpcResponse
            {
                Result = result,
                Id = request.Id
            });
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error handling stdio initialize");
            return Task.FromResult(new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to initialize: {ex.Message}"),
                Id = request.Id
            });
        }
    }

    private JsonRpcResponse HandleToolsListAsync(JsonRpcRequest request)
    {
        try
        {
            var tools = _handler.GetAvailableTools();
            var response = new ToolsListResponse { Tools = tools };

            return new JsonRpcResponse
            {
                Result = response,
                Id = request.Id
            };
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error listing tools in stdio MCP");
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to list tools: {ex.Message}"),
                Id = request.Id
            };
        }
    }

    private async Task<JsonRpcResponse> HandleToolsCallAsync(JsonRpcRequest request, CancellationToken cancellationToken)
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

            var result = await _handler.ExecuteToolAsync(toolParams.Name, toolParams.Arguments ?? new(), cancellationToken);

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
            Logger.Error(ex, "Error calling tool in stdio MCP");
            return new JsonRpcResponse
            {
                Error = JsonRpcError.InternalError($"Failed to execute tool: {ex.Message}"),
                Id = request.Id
            };
        }
    }

    /// <summary>
    /// Requests graceful shutdown of the MCP stdio server.
    /// </summary>
    public void Stop()
    {
        _cancellationTokenSource.Cancel();
    }
}

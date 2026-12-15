namespace Tailgrab.MCP;

/// <summary>
/// Shared interface for MCP server operations across different transports (HTTP JSON-RPC, Stdio, etc).
/// Abstracts the core tool discovery and execution logic.
/// </summary>
public interface IMcpServerHandler
{
    /// <summary>
    /// Gets the list of available tools.
    /// </summary>
    List<McpToolDefinition> GetAvailableTools();

    /// <summary>
    /// Executes a tool by name with the provided arguments.
    /// </summary>
    Task<Tools.McpToolResult> ExecuteToolAsync(string toolName, Dictionary<string, object> arguments, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets protocol and server information.
    /// </summary>
    (string ProtocolVersion, string ServerName, string ServerVersion) GetServerInfo();
}

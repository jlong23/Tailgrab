# Quick Test Guide - OpenAI MCP REST Endpoints

## Verify Everything Works

### 1. Check Server is Running
```bash
curl http://localhost:7575/
# Response: {"status":"MCP Server running (JSON-RPC 2.0)"}
```

### 2. See Available Tools
```bash
curl http://localhost:7575/tools
# Response: {"tools":[{"name":"watched_groups","description":"...","inputSchema":{...}},...]}
```

### 3. View Complete OpenAPI Spec
```bash
curl http://localhost:7575/openapi.json | jq '.'
```

### 4. Check Tool Endpoints Exist
```bash
# See all available paths
curl http://localhost:7575/openapi.json | jq '.paths | keys'

# You should see:
# [
#   "/tools",
#   "/tools/call",
#   "/watched_avatars",
#   "/watched_groups",
#   ... other tools
# ]
```

### 5. Test Individual Tool - GET Method
```bash
# Test watched_groups (no parameters)
curl http://localhost:7575/watched_groups

# Test with parameters (if the tool accepts any)
curl "http://localhost:7575/watched_groups?param1=value1"

# Expected response:
# {"success":true,"data":{...tool result...}}
```

### 6. Test Individual Tool - POST Method
```bash
curl -X POST http://localhost:7575/watched_groups \
  -H "Content-Type: application/json" \
  -d '{}'

# Expected response:
# {"success":true,"data":{...tool result...}}
```

### 7. Test Error Handling
```bash
# Try a tool that doesn't exist
curl http://localhost:7575/nonexistent_tool

# Expected response: 404 Not Found or similar error
```

## Configure open-webui

1. In open-webui settings, add a new OpenAPI source
2. URL: `http://<your-machine-ip>:7575/openai.json`
3. open-webui should now:
   - Load the OpenAPI spec
   - Discover all available tools
   - Create endpoints for each tool
   - Successfully execute tools without 404 errors

## Verify Logs

Check application logs for:
```
Mapped REST endpoints for X tools
```

This confirms that:
- Tools were discovered ✓
- REST endpoints were created ✓
- MapToolEndpoints() executed successfully ✓

## Performance Notes

- **First request is slower** - tools are discovered on first `/openai.json` access
- **Endpoints are cached** - subsequent tool calls are fast
- **Multiple transports** - HTTP REST and JSON-RPC coexist

## Common Issues

### Issue: Still getting 404 for tool calls
**Solution**: 
- Restart the server
- Check that tools are being discovered: `curl http://localhost:7575/tools`
- Verify the tool name matches exactly (case-sensitive)

### Issue: OpenAPI spec doesn't show individual tools
**Solution**:
- Ensure tools are in `Tailgrab.MCP.Tools` namespace
- Tools must implement `IMcpTool` interface
- Check logs for "Mapped REST endpoints for X tools"

### Issue: Tool execution fails with error
**Solution**:
- Check request body format (JSON must be valid)
- Verify tool parameters using `curl http://localhost:7575/openai.json | jq '.paths."/{toolName}".post'`
- Check application logs for detailed error

## Advanced Testing

### Get tool schema
```bash
curl http://localhost:7575/openai.json | jq '.paths."/watched_groups".get'
```

### Get all tool input schemas
```bash
curl http://localhost:7575/openapi.json | jq '.components.schemas'
```

### Test JSON-RPC method (old way)
```bash
curl -X POST http://localhost:7575/rpc \
  -H "Content-Type: application/json" \
  -d '{
	"jsonrpc": "2.0",
	"method": "tools/call",
	"params": {
	  "name": "watched_groups",
	  "arguments": {}
	},
	"id": 1
  }'
```

## What Changed

### Before (Broken)
```
? open-webui requests /watched_groups
? Server has only /rpc endpoint
? HTTP 404 error
? Tool doesn't execute
```

### After (Fixed)
```
✓ open-webui requests /watched_groups
✓ Server created dynamic /watched_groups endpoint
✓ HTTP 200 success
✓ Tool executes and returns data
```

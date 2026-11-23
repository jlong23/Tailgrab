# OpenAI MCP REST Endpoints - Fix Summary

## Problem
open-webui was getting **404 errors** because:
- OpenAPI spec defined `/tools/call` endpoint
- open-webui tried to call `/watched_groups` and `/watched_avatars` directly
- Those endpoints didn't exist (only JSON-RPC `/rpc` existed)

```
open-webui                    TailGrab MCP Server
	|                              |
	+-- GET /watched_groups --> 404 NOT FOUND
	|
	+-- POST /watched_avatars --> 404 NOT FOUND
```

## Solution
Added **dynamic REST endpoints** for each discovered tool:

```
open-webui                    TailGrab MCP Server
	|
	+-- GET /watched_groups ----+
	|                           |
	+-- POST /watched_groups ---+--> MapToolEndpoints()
	|                           |
	+-- GET /watched_avatars ---+
	|                           ↓
	+-- POST /watched_avatars --+--> ExecuteToolByNameAsync()
									|
									↓
							[Tool Execution Result]
									|
									↓ JSON Response
							{ "success": true, "data": {...} }
```

## Implementation Details

### Dynamic Endpoint Mapping
Each tool now has TWO endpoints automatically created:

**GET Endpoint** (Query Parameters)
```
GET /{toolName}?arg1=value&arg2=value
```
- Parameters extracted from query string
- Passed to tool execution engine
- Returns JSON response

**POST Endpoint** (JSON Body)
```
POST /{toolName}
Content-Type: application/json

{
  "arg1": "value",
  "arg2": "value"
}
```
- Parameters from JSON request body
- Passed to tool execution engine
- Returns JSON response

### OpenAPI Spec Updates
The `/openai.json` endpoint now includes:

```yaml
paths:
  /watched_groups:
	get:
	  operationId: watched_groups
	  responses:
		200: { description: "Tool executed successfully" }
	post:
	  operationId: watched_groups_post
	  responses:
		200: { description: "Tool executed successfully" }

  /watched_avatars:
	get:
	  operationId: watched_avatars
	  responses:
		200: { description: "Tool executed successfully" }
	post:
	  operationId: watched_avatars_post
	  responses:
		200: { description: "Tool executed successfully" }

  # ... and so on for each discovered tool
```

## Result
✅ open-webui now gets **200 OK** responses  
✅ Tools execute correctly  
✅ Data is returned in expected format  
✅ OpenAPI spec accurately reflects available endpoints  

## Code Flow

```
HTTP Request (GET /watched_groups)
		↓
MapToolEndpoints() handler
		↓
Extract parameters (from query string or JSON body)
		↓
ExecuteToolByNameAsync("watched_groups", arguments)
		↓
Tool execution logic (WatchedGroups.ExecuteAsync)
		↓
Return McpToolResult (Success + Data)
		↓
Serialize to JSON response
		↓
HTTP 200 OK
```

## Files Modified
- `src/MCP/McpServer.cs`
  - Added `MapToolEndpoints()` method - creates REST endpoints dynamically
  - Added `BuildParametersFromSchema()` helper - converts schemas to OpenAPI parameters
  - Updated `HandleOpenAIConfigAsync()` - adds individual tool paths to spec
  - Updated route mapping to call `MapToolEndpoints()` at startup

## Testing

```bash
# See what endpoints are available
curl http://localhost:7575/openai.json | jq '.paths | keys'

# Call a tool via REST
curl http://localhost:7575/watched_groups

# Call with arguments
curl -X POST http://localhost:7575/watched_avatars \
  -H "Content-Type: application/json" \
  -d '{}'
```

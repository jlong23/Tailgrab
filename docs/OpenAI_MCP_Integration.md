# OpenAI MCP Integration Guide

## Issue Fixed: 404 Errors When Calling Tools

The previous implementation defined `/tools/call` in the OpenAPI spec, but open-webui expected actual REST endpoints for each individual tool. This has been **fixed** by:

1. **Adding dynamic REST endpoints** for each tool discovered by the MCP server
2. **Updating the OpenAPI spec** to include individual tool paths
3. **Supporting both GET and POST methods** for each tool

### Now Available Endpoints

Each discovered tool automatically gets REST endpoints:

**GET endpoint** (query parameters):
```
GET /watched_groups
GET /watched_avatars
GET /any_tool_name
```

**POST endpoint** (JSON body):
```
POST /watched_groups
POST /watched_avatars
POST /any_tool_name
```

### Example Requests

#### GET Request (Query Parameters):
```bash
curl "http://localhost:7575/watched_groups"
curl "http://localhost:7575/watched_avatars?arg1=value"
```

#### POST Request (JSON Body):
```bash
curl -X POST http://localhost:7575/watched_groups \
  -H "Content-Type: application/json" \
  -d '{"arg1": "value1", "arg2": "value2"}'
```

#### Response Format:
```json
{
  "success": true,
  "data": {
	"timestamp": "2024-01-15T10:30:00Z",
	"total_count": 42,
	"recent_items": [...]
  }
}
```

## OpenAPI Specification

The `/openapi.json` endpoint now returns a complete OpenAPI 3.0 specification that includes:

1. **Individual tool paths**
   ```
   GET /{toolName}     - Execute tool with query parameters
   POST /{toolName}    - Execute tool with JSON body
   ```

2. **JSON-RPC endpoint**
   ```
   POST /tools/call    - Traditional JSON-RPC 2.0 method
   GET /tools          - List all available tools
   ```

3. **Tool parameters** - Extracted from each tool's input schema and converted to OpenAPI parameters

4. **Complete schema definitions** - Each tool's input schema in the components section

## Endpoints Summary

| Endpoint | Method | Description |
|----------|--------|-------------|
| `/openai.json` | GET | OpenAPI 3.0 specification |
| `/tools` | GET | List all available tools |
| `/{toolName}` | GET | Execute tool via query parameters |
| `/{toolName}` | POST | Execute tool via JSON body |
| `/rpc` | POST | JSON-RPC 2.0 endpoint |
| `/` | POST | JSON-RPC 2.0 endpoint (alias) |

## open-webui Configuration

1. **Point to OpenAPI spec**: `http://<your-machine-ip>:7575/openai.json`
2. **Server automatically**:
   - Discovers all available tools
   - Creates REST endpoints for each tool
   - Maps them to the OpenAPI spec
   - Handles tool execution properly

## Features

✅ **REST Endpoints** - Each tool gets `/toolName` GET and POST endpoints
✅ **OpenAPI 3.0 Compliant** - Full specification with proper schema validation
✅ **Tool Discovery** - All tools automatically listed and documented
✅ **Input Schemas** - Query parameters and JSON body support
✅ **Error Handling** - Proper error responses with status codes
✅ **Backward Compatible** - JSON-RPC 2.0 still works as before
✅ **Dynamic Routing** - New tools automatically get endpoints

## Testing with curl

### List available tools:
```bash
curl http://localhost:7575/tools
```

### View OpenAPI spec:
```bash
curl http://localhost:7575/openai.json | jq '.paths | keys'
```

### Execute watched_groups tool:
```bash
curl "http://localhost:7575/watched_groups"
```

### Execute with arguments (POST):
```bash
curl -X POST http://localhost:7575/watched_avatars \
  -H "Content-Type: application/json" \
  -d '{}'
```

## Troubleshooting

If open-webui still shows 404 errors:

1. **Verify the tool endpoint exists**:
   ```bash
   curl -v http://localhost:7575/{toolName}
   ```

2. **Check OpenAPI spec**:
   ```bash
   curl http://localhost:7575/openai.json | jq '.paths | keys'
   ```

3. **Check server logs** for the line: `Mapped REST endpoints for X tools`

4. **Ensure tools are being discovered**:
   ```bash
   curl http://localhost:7575/tools
   ```


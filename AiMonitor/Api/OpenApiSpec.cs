namespace AiMonitor.Api;

/// <summary>
/// Hand-maintained OpenAPI 3.0 description of the embedded HTTP backend.
/// Served at <c>/api/openapi.json</c> and consumed by the bundled Swagger UI
/// page at <c>/docs</c>.
/// </summary>
internal static class OpenApiSpec
{
    public static string Generate(int port) => Template.Replace("__PORT__", port.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private const string Template = """
    {
      "openapi": "3.0.3",
      "info": {
        "title": "AI Status Monitor API",
        "version": "1.0.3",
        "description": "Local backend that exposes the monitored status snapshot, the provider catalogue, the history log, and the user configuration. Reads only public provider status pages; never accepts customer API keys or AI traffic."
      },
      "servers": [
        { "url": "http://127.0.0.1:__PORT__", "description": "Local backend" }
      ],
      "tags": [
        { "name": "Status", "description": "Monitored provider status" },
        { "name": "Providers", "description": "Catalogue and enabled set" },
        { "name": "Config", "description": "Application configuration" },
        { "name": "History", "description": "Recent status transitions" },
        { "name": "SLA", "description": "Historical uptime % per provider" },
        { "name": "Incidents", "description": "Detailed incident intervals" },
        { "name": "Components", "description": "Per-component status as reported by the provider" },
        { "name": "Health", "description": "Liveness and metadata" }
      ],
      "components": {
        "securitySchemes": {
          "bearerAuth": {
            "type": "http",
            "scheme": "bearer",
            "bearerFormat": "opaque",
            "description": "Token shown in the API Configuration window. Required when 'Require Bearer token' is enabled."
          }
        },
        "schemas": {
          "ErrorResponse": {
            "type": "object",
            "properties": { "error": { "type": "string" } }
          },
          "ProviderStatus": {
            "type": "object",
            "properties": {
              "provider_id":  { "type": "string", "example": "openai" },
              "provider_name":{ "type": "string", "example": "OpenAI" },
              "status":       { "type": "string", "enum": ["Operational","Degraded","Partial Outage","Major Outage","Maintenance","Unknown"] },
              "description":  { "type": "string" },
              "incident_title":{ "type": "string" },
              "maintenance_title":{ "type": "string" },
              "provider_updated_at":{ "type": "string", "format": "date-time", "nullable": true },
              "last_checked_at":{ "type": "string", "format": "date-time" },
              "source_url":   { "type": "string", "format": "uri" },
              "fetch_error":  { "type": "string" }
            }
          },
          "StatusResponse": {
            "type": "object",
            "properties": {
              "generated_at": { "type": "string", "format": "date-time", "nullable": true },
              "summary": {
                "type": "object",
                "additionalProperties": { "type": "integer" },
                "example": {
                  "Operational": 3, "Degraded": 0, "Partial Outage": 0,
                  "Major Outage": 0, "Maintenance": 0, "Unknown": 0
                }
              },
              "statuses": { "type": "array", "items": { "$ref": "#/components/schemas/ProviderStatus" } }
            }
          },
          "ProviderCatalogueEntry": {
            "type": "object",
            "properties": {
              "id": { "type": "string" },
              "name": { "type": "string" },
              "status_url": { "type": "string", "format": "uri" },
              "default": { "type": "boolean" },
              "enabled": { "type": "boolean" }
            }
          },
          "EnabledRequest": {
            "type": "object",
            "required": ["enabled"],
            "properties": {
              "enabled": { "type": "array", "items": { "type": "string" }, "example": ["openai","anthropic"] }
            }
          },
          "ApiSettings": {
            "type": "object",
            "properties": {
              "enabled":              { "type": "boolean" },
              "require_token":        { "type": "boolean" },
              "token":                { "type": "string" },
              "rate_limit_enabled":   { "type": "boolean" },
              "rate_limit_per_minute":{ "type": "integer", "minimum": 1 },
              "ip_whitelist":         { "type": "array", "items": { "type": "string" } },
              "ip_blacklist":         { "type": "array", "items": { "type": "string" } }
            }
          },
          "AppConfig": {
            "type": "object",
            "properties": {
              "port":             { "type": "integer" },
              "refresh_seconds":  { "type": "integer" },
              "always_on_top":    { "type": "boolean" },
              "sticky_mode":      { "type": "boolean" },
              "sound_enabled":    { "type": "boolean" },
              "enabled_providers":{ "type": "array", "items": { "type": "string" } },
              "api":              { "$ref": "#/components/schemas/ApiSettings" }
            }
          },
          "SlaWindows": {
            "type": "object",
            "description": "SLA percentage per lookback window. Computed by merging non-operational interval data; only Partial Outage and Major Outage count toward downtime — Degraded, Maintenance and Unknown are excluded. A field is null when our recorded data does not cover at least 80% of the window (avoids a misleading 100%).",
            "properties": {
              "h24": { "type": "number", "format": "double", "nullable": true, "example": 99.95 },
              "d7":  { "type": "number", "format": "double", "nullable": true, "example": 99.91 },
              "d30": { "type": "number", "format": "double", "nullable": true, "example": 99.88 },
              "d90": { "type": "number", "format": "double", "nullable": true, "example": 99.83 }
            }
          },
          "SlaEntry": {
            "type": "object",
            "properties": {
              "provider_id":   { "type": "string" },
              "provider_name": { "type": "string" },
              "current_status":{ "type": "string" },
              "windows":       { "$ref": "#/components/schemas/SlaWindows" },
              "trend": {
                "type": "object",
                "description": "Current SLA minus the SLA over the equivalent window immediately before, in percentage points. Null when either side lacks coverage.",
                "properties": {
                  "d7":  { "type": "number", "format": "double", "nullable": true },
                  "d30": { "type": "number", "format": "double", "nullable": true },
                  "d90": { "type": "number", "format": "double", "nullable": true }
                }
              },
              "previous": {
                "type": "object",
                "description": "SLA percentage over the previous (older) window — exposed so clients can build their own trend visualisation.",
                "properties": {
                  "d7":  { "type": "number", "format": "double", "nullable": true },
                  "d30": { "type": "number", "format": "double", "nullable": true },
                  "d90": { "type": "number", "format": "double", "nullable": true }
                }
              }
            }
          },
          "ComponentStatus": {
            "type": "object",
            "properties": {
              "id":         { "type": "string" },
              "name":       { "type": "string", "example": "claude.ai" },
              "status":     { "type": "string", "enum": ["Operational","Degraded","Partial Outage","Major Outage","Maintenance","Unknown"] },
              "updated_at": { "type": "string", "format": "date-time", "nullable": true },
              "description":{ "type": "string" }
            }
          },
          "IncidentInterval": {
            "type": "object",
            "properties": {
              "incident_id":  { "type": "string", "example": "sp-mr0g123" },
              "provider_id":  { "type": "string", "example": "openai" },
              "title":        { "type": "string" },
              "severity":     { "type": "string", "enum": ["Operational","Degraded","Partial Outage","Major Outage","Maintenance","Unknown"] },
              "start":        { "type": "string", "format": "date-time" },
              "end":          { "type": "string", "format": "date-time", "nullable": true,
                                 "description": "null means the incident is still ongoing." },
              "source":       { "type": "string", "enum": ["import","live"] }
            }
          },
          "HistoryEvent": {
            "type": "object",
            "properties": {
              "at":              { "type": "string", "format": "date-time" },
              "provider_id":     { "type": "string" },
              "provider_name":   { "type": "string" },
              "previous_status": { "type": "string" },
              "new_status":      { "type": "string" },
              "incident_title":  { "type": "string" },
              "maintenance_title":{ "type": "string" },
              "description":     { "type": "string" },
              "source_url":      { "type": "string", "format": "uri" }
            }
          }
        }
      },
      "security": [ { "bearerAuth": [] } ],
      "paths": {
        "/api/health": {
          "get": {
            "tags": ["Health"], "summary": "Liveness probe", "security": [],
            "responses": {
              "200": {
                "description": "OK",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": { "ok": { "type": "boolean" }, "time": { "type": "string", "format": "date-time" } }
                }}}
              }
            }
          }
        },
        "/api/status": {
          "get": {
            "tags": ["Status"], "summary": "Latest snapshot of every monitored provider",
            "responses": {
              "200": { "description": "Snapshot", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/StatusResponse" }}}},
              "401": { "description": "Missing or invalid bearer token", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ErrorResponse" }}}},
              "429": { "description": "Rate limit exceeded" }
            }
          }
        },
        "/api/providers": {
          "get": {
            "tags": ["Providers"], "summary": "Full provider catalogue with enabled flags",
            "responses": {
              "200": {
                "description": "Providers",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": { "providers": { "type": "array", "items": { "$ref": "#/components/schemas/ProviderCatalogueEntry" }}}
                }}}
              }
            }
          }
        },
        "/api/providers/enabled": {
          "post": {
            "tags": ["Providers"], "summary": "Replace the list of enabled provider IDs",
            "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/EnabledRequest" }}}},
            "responses": {
              "200": { "description": "Updated configuration", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/AppConfig" }}}},
              "400": { "description": "Invalid body or unknown provider id", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ErrorResponse" }}}}
            }
          }
        },
        "/api/config": {
          "get": {
            "tags": ["Config"], "summary": "Current configuration document",
            "responses": { "200": { "description": "Config", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/AppConfig" }}}}}
          },
          "post": {
            "tags": ["Config"], "summary": "Replace the entire configuration document",
            "requestBody": { "required": true, "content": { "application/json": { "schema": { "$ref": "#/components/schemas/AppConfig" }}}},
            "responses": {
              "200": { "description": "Updated configuration", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/AppConfig" }}}},
              "400": { "description": "Invalid body or unknown provider id" }
            }
          }
        },
        "/api/refresh-now": {
          "post": {
            "tags": ["Status"], "summary": "Trigger an immediate refresh",
            "responses": {
              "202": { "description": "Queued",
                "content": { "application/json": { "schema": { "type": "object", "properties": { "status": { "type": "string" }}}}}}
            }
          }
        },
        "/api/sla": {
          "get": {
            "tags": ["SLA"],
            "summary": "Computed SLA percentages for every monitored provider",
            "responses": {
              "200": {
                "description": "SLA summary",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": {
                    "generated_at": { "type": "string", "format": "date-time" },
                    "sla_excludes": { "type": "array", "items": { "type": "string" }, "example": ["Degraded","Maintenance","Unknown"] },
                    "providers": { "type": "array", "items": { "$ref": "#/components/schemas/SlaEntry" } }
                  }
                }}}
              }
            }
          }
        },
        "/api/sla/{providerId}": {
          "get": {
            "tags": ["SLA"],
            "summary": "Computed SLA percentages for a single provider",
            "parameters": [
              { "name": "providerId", "in": "path", "required": true, "schema": { "type": "string" }, "example": "openai" }
            ],
            "responses": {
              "200": { "description": "SLA entry", "content": { "application/json": { "schema": { "$ref": "#/components/schemas/SlaEntry" }}}},
              "404": { "description": "Unknown provider id" }
            }
          }
        },
        "/api/incidents": {
          "get": {
            "tags": ["Incidents"],
            "summary": "Every incident interval recorded by the app (imported + live)",
            "responses": {
              "200": { "description": "Incidents",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": { "incidents": { "type": "array", "items": { "$ref": "#/components/schemas/IncidentInterval" }}}
                }}}
              }
            }
          }
        },
        "/api/incidents/{providerId}": {
          "get": {
            "tags": ["Incidents"],
            "summary": "Incident intervals for a single provider",
            "parameters": [
              { "name": "providerId", "in": "path", "required": true, "schema": { "type": "string" } }
            ],
            "responses": {
              "200": { "description": "Incidents",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": {
                    "provider_id": { "type": "string" },
                    "incidents":   { "type": "array", "items": { "$ref": "#/components/schemas/IncidentInterval" }}
                  }
                }}}},
              "404": { "description": "Unknown provider id" }
            }
          }
        },
        "/api/components/{providerId}": {
          "get": {
            "tags": ["Components"],
            "summary": "Sub-component statuses as reported on the provider's status page",
            "parameters": [
              { "name": "providerId", "in": "path", "required": true, "schema": { "type": "string" }, "example": "anthropic" }
            ],
            "responses": {
              "200": { "description": "Components",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": {
                    "provider_id": { "type": "string" },
                    "components":  { "type": "array", "items": { "$ref": "#/components/schemas/ComponentStatus" }}
                  }
                }}}},
              "404": { "description": "Unknown provider id" }
            }
          }
        },
        "/api/history": {
          "get": {
            "tags": ["History"], "summary": "Most-recent-first list of status transitions",
            "responses": {
              "200": { "description": "Events",
                "content": { "application/json": { "schema": {
                  "type": "object",
                  "properties": { "events": { "type": "array", "items": { "$ref": "#/components/schemas/HistoryEvent" }}}
                }}}
              }
            }
          }
        }
      }
    }
    """;
}

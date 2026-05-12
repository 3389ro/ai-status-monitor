namespace AiMonitor.Api;

/// <summary>
/// Tiny HTML page that wires Swagger UI (loaded from a CDN) to the local
/// <c>/api/openapi.json</c> document. Served at <c>/docs</c>.
/// </summary>
internal static class SwaggerUi
{
    public const string Html = """
    <!DOCTYPE html>
    <html lang="en">
    <head>
      <meta charset="UTF-8">
      <title>AI Status Monitor — API Docs</title>
      <meta name="viewport" content="width=device-width, initial-scale=1">
      <link rel="stylesheet" href="https://unpkg.com/swagger-ui-dist@5/swagger-ui.css">
      <style>
        html, body { margin: 0; padding: 0; background: #fafbfc; }
        .topbar { display: none; }
        #title-strip {
          font-family: -apple-system, "Segoe UI", system-ui, sans-serif;
          padding: 18px 24px;
          background: #1A2B3C; color: white;
        }
        #title-strip h1 { margin: 0; font-size: 18px; font-weight: 600; }
        #title-strip p  { margin: 4px 0 0; font-size: 12px; color: #ACB7C2; }
      </style>
    </head>
    <body>
      <div id="title-strip">
        <h1>AI Status Monitor — API</h1>
        <p>Read-only access to the official provider status snapshot, plus configuration endpoints.</p>
      </div>
      <div id="swagger-ui"></div>
      <script src="https://unpkg.com/swagger-ui-dist@5/swagger-ui-bundle.js" crossorigin></script>
      <script>
        window.onload = function () {
          window.ui = SwaggerUIBundle({
            url: '/api/openapi.json',
            dom_id: '#swagger-ui',
            deepLinking: true,
            presets: [ SwaggerUIBundle.presets.apis ],
            layout: 'BaseLayout',
            persistAuthorization: true,
          });
        };
      </script>
    </body>
    </html>
    """;
}
